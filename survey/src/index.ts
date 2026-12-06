/**
 * Glass-Rea's survey. POST /answers with the JSON from Settings > About > Send feedback; answers are kept in D1
 * (migrations/). Nothing that names the sender is kept: the address only feeds a salted, daily hash for the limit.
 */
import { BODY_MAX, PER_DAY, PER_SENDER_PER_DAY, limitRefusal, parseAnswer, senderAddress, senderKey } from "./answer.ts";

interface Env {
  DB: D1Database;
  SENDER_SALT: string;
}

function reply(status: number, body: object, headers: Record<string, string> = {}): Response {
  return new Response(JSON.stringify(body), {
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

export default {
  async fetch(request: Request, env: Env): Promise<Response> {
    const url = new URL(request.url);
    if (url.pathname !== "/answers") return reply(404, { error: "Not found." });
    if (request.method !== "POST") return reply(405, { error: "Use POST." }, { allow: "POST" });
    if (!(request.headers.get("content-type") ?? "").toLowerCase().startsWith("application/json"))
      return reply(415, { error: "Send JSON." });

    const text = await readBody(request, BODY_MAX);
    if (text === null) return reply(413, { error: "The answer is too large." });
    let answer;
    try {
      answer = parseAnswer(JSON.parse(text));
    } catch (e) {
      return reply(400, { error: e instanceof SyntaxError ? "That isn't valid JSON." : (e as Error).message });
    }

    const now = new Date();
    const day = now.toISOString().slice(0, 10);
    const sender = await senderKey(env.SENDER_SALT, senderAddress(request.headers.get("cf-connecting-ip") ?? "unknown"), day);
    await forgetEarlierDays(env, day);

    // Each check and its write are one statement, so answers sent at the same moment can't all slip under a limit.
    const counted = await env.DB.prepare(
      "INSERT INTO senders (key, day, count) VALUES (?, ?, 1) ON CONFLICT (key) DO UPDATE SET count = count + 1 WHERE count < ? RETURNING count",
    ).bind(sender, day, PER_SENDER_PER_DAY).first<number>("count");
    if (counted === null) return reply(429, { error: limitRefusal(PER_SENDER_PER_DAY, 0) });

    const kept = await env.DB.prepare(
      "INSERT INTO answers (created, version, channel, more_languages, languages, other_language, more_asks, notes) " +
      "SELECT ?, ?, ?, ?, ?, ?, ?, ? WHERE (SELECT COUNT(*) FROM answers WHERE created >= ?) < ?",
    ).bind(now.toISOString(), answer.version, answer.channel, answer.moreLanguages === null ? null : answer.moreLanguages ? 1 : 0,
      answer.languages.join(","), answer.otherLanguage, answer.moreAsks === null ? null : answer.moreAsks ? 1 : 0, answer.notes,
      day, PER_DAY).run();
    if (!kept.meta.changes) return reply(429, { error: limitRefusal(0, PER_DAY) });
    return reply(201, { ok: true });
  },

  /** Daily (wrangler.jsonc): clears earlier days' counts even when no answer has come in since. */
  async scheduled(controller: ScheduledController, env: Env): Promise<void> {
    await forgetEarlierDays(env, new Date(controller.scheduledTime).toISOString().slice(0, 10));
  },
} satisfies ExportedHandler<Env>;
