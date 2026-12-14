/** What the app sends (Core/Survey/SurveyForm.cs builds it), checked before anything is kept. */
import form from "../form.json" with { type: "json" };

export interface Answer {
  version: string;
  channel: "store" | "setup";
  /** null when the language question was left unanswered. */
  moreLanguages: boolean | null;
  languages: string[];
  otherLanguage: string;
  /** Would they like to be asked for feedback, or told what's new, now and then; null when unanswered. */
  moreAsks: boolean | null;
  notes: string;
}

export const LANGUAGE_IDS: ReadonlySet<string> = new Set(form.languages.map((l) => l.id));
export const NOTES_MAX = form.notesMax;
export const OTHER_LANGUAGE_MAX = form.otherLanguageMax;
/** The largest request read, well above the largest valid answer. */
export const BODY_MAX = 16_384;
/** Answers one sender may send in a day, and answers kept in a day from everyone together. */
export const PER_SENDER_PER_DAY = 3;
export const PER_DAY = 1000;

export const VERSION = /^\d{1,4}\.\d{1,4}\.\d{1,4}$/;

/** Trimmed text with control characters other than line breaks and tabs removed. */
export function clean(s: string): string {
  return s.replace(/[\u0000-\u0008\u000B\u000C\u000E-\u001F\u007F]/g, "").trim();
}

function text(v: unknown, label: string, max: number): string {
  if (v === undefined || v === null) return "";
  if (typeof v !== "string") throw new Error(`${label} must be text.`);
  const s = clean(v);
  if (s.length > max) throw new Error(`${label} is too long (at most ${max} characters).`);
  return s;
}

/** The answer, or an error whose message says what's wrong with it. */
export function parseAnswer(body: unknown): Answer {
  if (typeof body !== "object" || body === null || Array.isArray(body)) throw new Error("The answer must be a JSON object.");
  const b = body as Record<string, unknown>;

  if (typeof b.version !== "string" || !VERSION.test(b.version)) throw new Error("version must look like 1.2.13.");
  if (b.channel !== "store" && b.channel !== "setup") throw new Error("channel must be store or setup.");
  const moreLanguages = b.moreLanguages ?? null;
  if (moreLanguages !== null && typeof moreLanguages !== "boolean") throw new Error("moreLanguages must be true, false or null.");

  const raw = b.languages ?? [];
  if (!Array.isArray(raw)) throw new Error("languages must be a list.");
  const languages: string[] = [];
  for (const id of raw) {
    if (typeof id !== "string" || !LANGUAGE_IDS.has(id)) throw new Error("languages has an unknown language.");
    if (!languages.includes(id)) languages.push(id);
  }
  const otherLanguage = text(b.otherLanguage, "otherLanguage", OTHER_LANGUAGE_MAX);
  if (moreLanguages !== true && (languages.length > 0 || otherLanguage)) throw new Error("Languages were picked, but moreLanguages isn't true.");

  const moreAsks = b.moreAsks ?? null;
  if (moreAsks !== null && typeof moreAsks !== "boolean") throw new Error("moreAsks must be true, false or null.");

  const notes = text(b.notes, "notes", NOTES_MAX);
  if (moreLanguages === null && moreAsks === null && !notes) throw new Error("The answer is empty.");
  return { version: b.version, channel: b.channel, moreLanguages, languages, otherLanguage, moreAsks, notes };
}

/** Why an answer can't be kept today, or null when it can. */
export function limitRefusal(senderToday: number, everyoneToday: number): string | null {
  if (senderToday >= PER_SENDER_PER_DAY) return "You've sent several answers today. Please try again tomorrow.";
  if (everyoneToday >= PER_DAY) return "The survey has had a lot of answers today. Please try again tomorrow.";
  return null;
}

/**
 * What counts as one sender: an IPv4 address, or an IPv6 address's /64, since one connection is given a whole /64 and
 * could otherwise send from a new address each time.
 */
export function senderAddress(ip: string): string {
  const address = ip.trim().toLowerCase();
  if (!address.includes(":")) return address;
  const last = address.slice(address.lastIndexOf(":") + 1);
  if (last.includes(".")) return last; // IPv4 written inside IPv6 (::ffff:203.0.113.7)
  const [head, tail = ""] = address.split("::");
  const front = head ? head.split(":") : [];
  const back = address.includes("::") && tail ? tail.split(":") : [];
  const groups = [...front, ...Array(Math.max(0, 8 - front.length - back.length)).fill("0"), ...back];
  return groups.slice(0, 4).map((g) => parseInt(g || "0", 16).toString(16)).join(":") + "::/64";
}

/** The sender's key for the day's limit: never the address itself, and different each day. */
export async function senderKey(salt: string, address: string, day: string): Promise<string> {
  const bytes = new TextEncoder().encode(`${salt}\n${address}\n${day}`);
  const hash = new Uint8Array(await crypto.subtle.digest("SHA-256", bytes));
  return Array.from(hash.subarray(0, 16), (x) => x.toString(16).padStart(2, "0")).join("");
}
