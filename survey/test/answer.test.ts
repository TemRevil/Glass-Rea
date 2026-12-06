import { test } from "node:test";
import assert from "node:assert/strict";
import { NOTES_MAX, PER_DAY, PER_SENDER_PER_DAY, limitRefusal, parseAnswer, senderAddress, senderKey } from "../src/answer.ts";

const good = { version: "1.2.13", channel: "store", moreLanguages: true, languages: ["ar", "fr"], otherLanguage: "Swahili", moreAsks: false, notes: "Nice app." };

test("a full answer is kept as sent", () => {
  assert.deepEqual(parseAnswer(good), good);
});

test("English is fine, with no notes, is an answer", () => {
  assert.deepEqual(parseAnswer({ version: "1.2.13", channel: "setup", moreLanguages: false }),
    { version: "1.2.13", channel: "setup", moreLanguages: false, languages: [], otherLanguage: "", moreAsks: null, notes: "" });
});

test("notes alone, with the language question unanswered, are an answer; nothing at all isn't", () => {
  assert.deepEqual(parseAnswer({ version: "1.2.13", channel: "store", moreLanguages: null, notes: "Hi" }),
    { version: "1.2.13", channel: "store", moreLanguages: null, languages: [], otherLanguage: "", moreAsks: null, notes: "Hi" });
  assert.equal(parseAnswer({ version: "1.2.13", channel: "store", notes: "Hi" }).moreLanguages, null);
  assert.throws(() => parseAnswer({ version: "1.2.13", channel: "store", moreLanguages: null, notes: "  " }), /empty/);
});

test("question 2 alone is an answer, and must be true, false or null", () => {
  assert.equal(parseAnswer({ version: "1.2.13", channel: "store", moreAsks: true }).moreAsks, true);
  assert.equal(parseAnswer({ version: "1.2.13", channel: "store", moreAsks: false }).moreAsks, false);
  assert.throws(() => parseAnswer({ ...good, moreAsks: "no" }), /moreAsks must be/);
  assert.throws(() => parseAnswer({ version: "1.2.13", channel: "store", moreAsks: null }), /empty/);
});

test("languages outside the list are refused", () => {
  assert.throws(() => parseAnswer({ ...good, languages: ["ar", "xx"] }), /unknown language/);
  assert.throws(() => parseAnswer({ ...good, languages: [1] }), /unknown language/);
  assert.throws(() => parseAnswer({ ...good, languages: "ar" }), /must be a list/);
});

test("a language picked twice is kept once", () => {
  assert.deepEqual(parseAnswer({ ...good, languages: ["ar", "ar"] }).languages, ["ar"]);
});

test("picked languages with moreLanguages false are refused", () => {
  assert.throws(() => parseAnswer({ ...good, moreLanguages: false, otherLanguage: "" }), /moreLanguages isn't true/);
  assert.throws(() => parseAnswer({ ...good, moreLanguages: false, languages: [] }), /moreLanguages isn't true/);
  assert.throws(() => parseAnswer({ ...good, moreLanguages: null, otherLanguage: "" }), /moreLanguages isn't true/);
});

test("notes longer than the limit are refused, and at the limit kept", () => {
  assert.equal(parseAnswer({ ...good, notes: "a".repeat(NOTES_MAX) }).notes.length, NOTES_MAX);
  assert.throws(() => parseAnswer({ ...good, notes: "a".repeat(NOTES_MAX + 1) }), /too long/);
});

test("control characters are dropped and line breaks kept", () => {
  assert.equal(parseAnswer({ ...good, notes: " one\u0000\u0007\r\ntwo\t " }).notes, "one\r\ntwo");
});

test("version, channel and moreLanguages must be what the app sends", () => {
  assert.throws(() => parseAnswer({ ...good, version: "1.2" }), /version/);
  assert.throws(() => parseAnswer({ ...good, version: "<script>" }), /version/);
  assert.throws(() => parseAnswer({ ...good, channel: "web" }), /channel/);
  assert.throws(() => parseAnswer({ ...good, moreLanguages: "yes" }), /moreLanguages must be/);
  assert.throws(() => parseAnswer([good]), /JSON object/);
  assert.throws(() => parseAnswer(null), /JSON object/);
});

test("a sender gets three answers a day, and everyone together a thousand", () => {
  assert.equal(limitRefusal(PER_SENDER_PER_DAY - 1, 0), null);
  assert.match(limitRefusal(PER_SENDER_PER_DAY, 0) ?? "", /several answers today/);
  assert.equal(limitRefusal(0, PER_DAY - 1), null);
  assert.match(limitRefusal(0, PER_DAY) ?? "", /a lot of answers today/);
});

test("the sender key hides the address and changes each day and with the salt", async () => {
  const k = await senderKey("salt", "203.0.113.7", "2026-12-06");
  assert.match(k, /^[0-9a-f]{32}$/);
  assert.ok(!k.includes("203"));
  assert.equal(k, await senderKey("salt", "203.0.113.7", "2026-12-06"));
  assert.notEqual(k, await senderKey("salt", "203.0.113.7", "2026-12-07"));
  assert.notEqual(k, await senderKey("other", "203.0.113.7", "2026-12-06"));
  assert.notEqual(k, await senderKey("salt", "203.0.113.8", "2026-12-06"));
});

test("an IPv6 sender is its /64, so new addresses in it count as the same sender", () => {
  assert.equal(senderAddress("2001:db8:aa:bb:1:2:3:4"), "2001:db8:aa:bb::/64");
  assert.equal(senderAddress("2001:DB8:AA:BB:ffff::9"), "2001:db8:aa:bb::/64");
  assert.equal(senderAddress("2001:db8::1"), "2001:db8:0:0::/64");
  assert.equal(senderAddress("2001:0db8:0000:00bb::"), "2001:db8:0:bb::/64");
  assert.equal(senderAddress("::1"), "0:0:0:0::/64");
  assert.equal(senderAddress("203.0.113.7"), "203.0.113.7");
  assert.equal(senderAddress("::ffff:203.0.113.7"), "203.0.113.7");
});
