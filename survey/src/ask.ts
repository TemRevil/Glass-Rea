/**
 * Question sets the app shows without an update: written as JSON in asks/, checked here, published to D1 with
 * `npm run ask -- publish asks/<id>.json`. The app reads the newest open one (GET /asks/current) and checks it with the
 * same limits (Core/Survey/RemoteAsk.cs reads them from form.json), then sends answers to POST /asks/answers.
 * Every text is plain, in each of form.json's languages, so a set can't carry code, links or markup into the app.
 */
import form from "../form.json" with { type: "json" };
import { VERSION, clean } from "./answer.ts";

export const LIMITS = form.asks;
export const LANGUAGES: readonly string[] = form.asks.languages;

export type Words = Record<string, string>;
export type QuestionType = "choice" | "choices" | "text" | "notes";
export interface Option { id: string; text: Words }
export interface Question { id: string; type: QuestionType; text: Words; options?: Option[] }
export interface QuestionSet { id: string; title: Words; message: Words; questions: Question[] }

export type Response = string | string[];
export interface AskAnswer {
  askId: string;
  version: string;
  channel: "store" | "setup";
  language: string;
  responses: Record<string, Response>;
}

const ID = /^[a-z0-9][a-z0-9-]*$/;

function object(v: unknown, label: string): Record<string, unknown> {
  if (typeof v !== "object" || v === null || Array.isArray(v)) throw new Error(`${label} must be an object.`);
  return v as Record<string, unknown>;
}

function id(v: unknown, label: string): string {
  if (typeof v !== "string" || !ID.test(v) || v.length > LIMITS.idMax)
    throw new Error(`${label} must be lowercase letters, digits and dashes, at most ${LIMITS.idMax} characters.`);
  return v;
}

/** One text in every language, each 1 to `max` characters, with no line breaks or markup. */
function words(v: unknown, label: string, max: number): Words {
  const o = object(v, label);
  const out: Words = {};
  for (const language of LANGUAGES) {
    const raw = o[language];
    if (typeof raw !== "string") throw new Error(`${label} needs its ${language} text.`);
    const s = clean(raw);
    if (!s || s.length > max) throw new Error(`${label} (${language}) must be 1 to ${max} characters.`);
    if (/[\r\n<>]/.test(s)) throw new Error(`${label} (${language}) must be one line of plain text.`);
    out[language] = s;
  }
  const extra = Object.keys(o).filter((k) => !LANGUAGES.includes(k));
  if (extra.length) throw new Error(`${label} has a language the app doesn't show: ${extra.join(", ")}.`);
  return out;
}

/** A question set, checked before it's published, or an error saying what's wrong with it. */
export function parseQuestionSet(body: unknown): QuestionSet {
  const b = object(body, "The question set");
  const questions = b.questions;
  if (!Array.isArray(questions) || questions.length === 0 || questions.length > LIMITS.questionsMax)
    throw new Error(`questions must hold 1 to ${LIMITS.questionsMax} questions.`);
  const seen = new Set<string>();
  const parsed = questions.map((raw, i): Question => {
    const q = object(raw, `Question ${i + 1}`);
    const qid = id(q.id, `Question ${i + 1}'s id`);
    if (seen.has(qid)) throw new Error(`Two questions have the id ${qid}.`);
    seen.add(qid);
    const type = q.type;
    if (type !== "choice" && type !== "choices" && type !== "text" && type !== "notes")
      throw new Error(`Question ${qid}'s type must be choice, choices, text or notes.`);
    const text = words(q.text, `Question ${qid}`, LIMITS.questionMax);
    if (type === "text" || type === "notes") {
      if (q.options !== undefined) throw new Error(`Question ${qid} is ${type}, so it has no options.`);
      return { id: qid, type, text };
    }
    if (!Array.isArray(q.options) || q.options.length < 2 || q.options.length > LIMITS.optionsMax)
      throw new Error(`Question ${qid} needs 2 to ${LIMITS.optionsMax} options.`);
    const ids = new Set<string>();
    const options = q.options.map((o, j): Option => {
      const option = object(o, `Question ${qid}'s option ${j + 1}`);
      const oid = id(option.id, `Question ${qid}'s option ${j + 1} id`);
      if (ids.has(oid)) throw new Error(`Question ${qid} has two options with the id ${oid}.`);
      ids.add(oid);
      return { id: oid, text: words(option.text, `Question ${qid}'s option ${oid}`, LIMITS.optionMax) };
    });
    return { id: qid, type, text, options };
  });
  return {
    id: id(b.id, "id"),
    title: words(b.title, "title", LIMITS.titleMax),
    message: words(b.message, "message", LIMITS.messageMax),
    questions: parsed,
  };
}

/** An answer to `set`, checked against it, or an error whose message says what's wrong. */
export function parseAskAnswer(body: unknown, set: QuestionSet): AskAnswer {
  const b = object(body, "The answer");
  if (b.askId !== set.id) throw new Error("That question set isn't open any more.");
  if (typeof b.version !== "string" || !VERSION.test(b.version)) throw new Error("version must look like 1.2.16.");
  if (b.channel !== "store" && b.channel !== "setup") throw new Error("channel must be store or setup.");
  if (typeof b.language !== "string" || !LANGUAGES.includes(b.language)) throw new Error("language must be one the set is written in.");
  const raw = object(b.responses ?? {}, "responses");
  const known = new Map(set.questions.map((q) => [q.id, q]));
  const responses: Record<string, Response> = {};
  for (const [qid, value] of Object.entries(raw)) {
    const q = known.get(qid);
    if (!q) throw new Error(`There's no question ${qid} in this set.`);
    const options = new Set((q.options ?? []).map((o) => o.id));
    if (q.type === "choice") {
      if (typeof value !== "string" || !options.has(value)) throw new Error(`Question ${qid} takes one of its options.`);
      responses[qid] = value;
    } else if (q.type === "choices") {
      if (!Array.isArray(value) || value.some((v) => typeof v !== "string" || !options.has(v))) throw new Error(`Question ${qid} takes a list of its options.`);
      const picked = (q.options ?? []).map((o) => o.id).filter((o) => value.includes(o)); // in the set's order, once each
      if (picked.length) responses[qid] = picked;
    } else {
      if (typeof value !== "string") throw new Error(`Question ${qid} takes text.`);
      const max = q.type === "text" ? LIMITS.textMax : LIMITS.notesMax;
      const s = clean(value);
      if (s.length > max) throw new Error(`Question ${qid}'s answer is too long (at most ${max} characters).`);
      if (s) responses[qid] = s;
    }
  }
  if (Object.keys(responses).length === 0) throw new Error("The answer is empty.");
  return { askId: set.id, version: b.version, channel: b.channel, language: b.language, responses };
}
