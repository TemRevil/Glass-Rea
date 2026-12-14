/**
 * Glass-Rea's survey. POST /answers with the JSON from Settings > About > Send feedback; GET /asks/current for the
 * newest open question set (src/ask.ts) and POST /asks/answers for its answers. Everything is kept in D1
 * (migrations/). Nothing that names the sender is kept: the address only feeds a salted, daily hash for the limit,
 * shared by both kinds of answer.
 */
import { BODY_MAX, PER_DAY, PER_SENDER_PER_DAY, limitRefusal, parseAnswer, senderAddress, senderKey } from "./answer.ts";
import { parseAskAnswer, parseQuestionSet } from "./ask.ts";

interface Env {
  DB: D1Database;
  SENDER_SALT: string;
}

function reply(status: number, body: object | null, headers: Record<string, string> = {}): Response {
  return new Response(body === null ? null : JSON.stringify(body), {
    status,
    headers: { "content-type": "application/json; charset=utf-8", "cache-control": "no-store", ...headers },
  });
}

/** The request body as text, or null when it's larger than `max` bytes. */
async function readBody(request: Request, max: number): Promise<string | null> {
  const declared = Number(request.headers.get("content-length") ?? "0");
  if (declared > max) return null;
  if (!request.body) return "";
  const reader = request.body.getReader();
  const chunks: Uint8Array[] = [];
  let size = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    size += value.byteLength;
    if (size > max) { await reader.cancel(); return null; }
    chunks.push(value);
  }
  const all = new Uint8Array(size);
  let at = 0;
  for (const c of chunks) { all.set(c, at); at += c.byteLength; }
  return new TextDecoder().decode(all);
}

/** The limit's counts are kept for their own day only. */
async function forgetEarlierDays(env: Env, day: string): Promise<void> {
  await env.DB.prepare("DELETE FROM senders WHERE day < ?").bind(day).run();
}

/** Counts one answer against the sender's daily limit; false once they've reached it. */
async function countSender(env: Env, request: Request, day: string): Promise<boolean> {
  const sender = await senderKey(env.SENDER_SALT, senderAddress(request.headers.get("cf-connecting-ip") ?? "unknown"), day);
  await forgetEarlierDays(env, day);
  // The check and its write are one statement, so answers sent at the same moment can't all slip under the limit.
  const counted = await env.DB.prepare(
    "INSERT INTO senders (key, day, count) VALUES (?, ?, 1) ON CONFLICT (key) DO UPDATE SET count = count + 1 WHERE count < ? RETURNING count",
  ).bind(sender, day, PER_SENDER_PER_DAY).first<number>("count");
  return counted !== null;
}

/** The JSON body, or a reply saying why it can't be read. */
async function readJson(request: Request): Promise<{ body: unknown } | Response> {
  if (request.method !== "POST") return reply(405, { error: "Use POST." }, { allow: "POST" });
  if (!(request.headers.get("content-type") ?? "").toLowerCase().startsWith("application/json"))
    return reply(415, { error: "Send JSON." });
  const text = await readBody(request, BODY_MAX);
  if (text === null) return reply(413, { error: "The answer is too large." });
  try { return { body: JSON.parse(text) }; } catch { return reply(400, { error: "That isn't valid JSON." }); }
}

async function survey(request: Request, env: Env): Promise<Response> {
  const read = await readJson(request);
  if (read instanceof Response) return read;
  let answer;
  try { answer = parseAnswer(read.body); } catch (e) { return reply(400, { error: (e as Error).message }); }

  const now = new Date();
  const day = now.toISOString().slice(0, 10);
  if (!await countSender(env, request, day)) return reply(429, { error: limitRefusal(PER_SENDER_PER_DAY, 0) });
  const kept = await env.DB.prepare(
    "INSERT INTO answers (created, version, channel, more_languages, languages, other_language, more_asks, notes) " +
    "SELECT ?, ?, ?, ?, ?, ?, ?, ? WHERE (SELECT COUNT(*) FROM answers WHERE created >= ?) < ?",
  ).bind(now.toISOString(), answer.version, answer.channel, answer.moreLanguages === null ? null : answer.moreLanguages ? 1 : 0,
    answer.languages.join(","), answer.otherLanguage, answer.moreAsks === null ? null : answer.moreAsks ? 1 : 0, answer.notes,
    day, PER_DAY).run();
  if (!kept.meta.changes) return reply(429, { error: limitRefusal(0, PER_DAY) });
  return reply(201, { ok: true });
}

/** The newest open question set, as published; 204 when there's none. */
async function currentSet(request: Request, env: Env): Promise<Response> {
  if (request.method !== "GET") return reply(405, { error: "Use GET." }, { allow: "GET" });
  const definition = await env.DB.prepare("SELECT definition FROM asks WHERE closed IS NULL ORDER BY published DESC LIMIT 1")
    .first<string>("definition");
  // Every copy asks at most once a day; a few minutes' cache spares D1 when many ask at once.
  const cache = { "cache-control": "public, max-age=300" };
  return definition === null ? reply(204, null, cache) : reply(200, parseQuestionSet(JSON.parse(definition)), cache);
}

async function setAnswer(request: Request, env: Env): Promise<Response> {
  const read = await readJson(request);
  if (read instanceof Response) return read;
  const askId = (read.body as { askId?: unknown } | null)?.askId;
  const definition = typeof askId === "string"
    ? await env.DB.prepare("SELECT definition FROM asks WHERE id = ? AND closed IS NULL").bind(askId).first<string>("definition")
    : null;
  if (definition === null) return reply(410, { error: "These questions are closed now. Thank you all the same." });
  let answer;
  try { answer = parseAskAnswer(read.body, parseQuestionSet(JSON.parse(definition))); } catch (e) { return reply(400, { error: (e as Error).message }); }

  const now = new Date();
  const day = now.toISOString().slice(0, 10);
  if (!await countSender(env, request, day)) return reply(429, { error: limitRefusal(PER_SENDER_PER_DAY, 0) });
  const kept = await env.DB.prepare(
    "INSERT INTO ask_answers (created, ask_id, version, channel, language, responses) " +
    "SELECT ?, ?, ?, ?, ?, ? WHERE (SELECT COUNT(*) FROM ask_answers WHERE created >= ?) < ?",
  ).bind(now.toISOString(), answer.askId, answer.version, answer.channel, answer.language, JSON.stringify(answer.responses), day, PER_DAY).run();
  if (!kept.meta.changes) return reply(429, { error: limitRefusal(0, PER_DAY) });
  return reply(201, { ok: true });
}

export default {
  async fetch(request: Request, env: Env): Promise<Response> {
    switch (new URL(request.url).pathname) {
      case "/answers": return survey(request, env);
      case "/asks/current": return currentSet(request, env);
      case "/asks/answers": return setAnswer(request, env);
      default: return reply(404, { error: "Not found." });
    }
  },

  /** Daily (wrangler.jsonc): clears earlier days' counts even when no answer has come in since. */
  async scheduled(controller: ScheduledController, env: Env): Promise<void> {
    await forgetEarlierDays(env, new Date(controller.scheduledTime).toISOString().slice(0, 10));
  },
} satisfies ExportedHandler<Env>;
