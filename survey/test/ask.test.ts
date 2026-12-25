import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { LIMITS, parseAskAnswer, parseQuestionSet } from "../src/ask.ts";

const sample = JSON.parse(readFileSync(join(import.meta.dirname, "question-set.json"), "utf8"));
const set = parseQuestionSet(sample);
const answer = { askId: "example-ideas", version: "1.2.16", channel: "store", language: "zh-Hans", responses: { use: "apps", next: ["schedule", "reports"], notes: " 很好 " } };
const copy = () => JSON.parse(JSON.stringify(sample));

test("the sample set is kept as written", () => {
  assert.equal(set.id, "example-ideas");
  assert.deepEqual(set.questions.map((q) => q.type), ["choice", "choices", "notes"]);
});

test("every text needs every language, one plain line within its limit", () => {
  const noChinese = copy(); delete noChinese.title["zh-Hans"];
  assert.throws(() => parseQuestionSet(noChinese), /title needs its zh-Hans text/);
  const noFrench = copy(); delete noFrench.title.fr;
  assert.throws(() => parseQuestionSet(noFrench), /title needs its fr text/);
  const extra = copy(); extra.title.de = "Ein paar Fragen";
  assert.throws(() => parseQuestionSet(extra), /language the app doesn't show/);
  const markup = copy(); markup.message.en = "Click <a href='x'>here</a>";
  assert.throws(() => parseQuestionSet(markup), /plain text/);
  const long = copy(); long.title.en = "x".repeat(LIMITS.titleMax + 1);
  assert.throws(() => parseQuestionSet(long), /1 to 60 characters/);
});

test("questions are a known type, with unique ids, and options only where they belong", () => {
  const type = copy(); type.questions[0].type = "slider";
  assert.throws(() => parseQuestionSet(type), /type must be/);
  const twice = copy(); twice.questions[1].id = "use";
  assert.throws(() => parseQuestionSet(twice), /Two questions have the id use/);
  const one = copy(); one.questions[0].options = one.questions[0].options.slice(0, 1);
  assert.throws(() => parseQuestionSet(one), /2 to 8 options/);
  const notes = copy(); notes.questions[2].options = [];
  assert.throws(() => parseQuestionSet(notes), /has no options/);
  const many = copy(); many.questions = Array.from({ length: LIMITS.questionsMax + 1 }, (_, i) => ({ ...sample.questions[2], id: `q${i}` }));
  assert.throws(() => parseQuestionSet(many), /1 to 6 questions/);
  const badId = copy(); badId.id = "Not An Id";
  assert.throws(() => parseQuestionSet(badId), /lowercase letters/);
});

test("an answer is kept as the set allows: options in the set's order, text trimmed", () => {
  assert.deepEqual(parseAskAnswer(answer, set),
    { askId: "example-ideas", version: "1.2.16", channel: "store", language: "zh-Hans", responses: { use: "apps", next: ["reports", "schedule"], notes: "很好" } });
});

test("answers outside the set are refused", () => {
  assert.throws(() => parseAskAnswer({ ...answer, askId: "other" }, set), /isn't open/);
  assert.throws(() => parseAskAnswer({ ...answer, responses: { use: "nope" } }, set), /one of its options/);
  assert.throws(() => parseAskAnswer({ ...answer, responses: { next: ["reports", "nope"] } }, set), /list of its options/);
  assert.throws(() => parseAskAnswer({ ...answer, responses: { who: "x" } }, set), /no question who/);
  assert.throws(() => parseAskAnswer({ ...answer, responses: { notes: "x".repeat(LIMITS.notesMax + 1) } }, set), /too long/);
  assert.throws(() => parseAskAnswer({ ...answer, language: "de" }, set), /language/);
  assert.throws(() => parseAskAnswer({ ...answer, responses: { notes: "   ", next: [] } }, set), /empty/);
});
