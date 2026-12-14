/**
 * Question sets, from the command line (`npm run ask -- <command>`):
 *   check <file>     checks a set (asks/<id>.json) without publishing it
 *   publish <file>   checks it and makes it the set the app is offered; its id can't be used again
 *   close <id>       stops offering it; answers already sent stay
 *   list             every set, newest first, with its answer count
 *   answers <id>     its answers, newest first
 * Each runs `wrangler d1 execute glass-rea --remote` through Node itself, so no shell reads the SQL.
 */
import { execFileSync } from "node:child_process";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { parseQuestionSet } from "../src/ask.ts";

const quote = (s: string) => `'${s.replace(/'/g, "''")}'`;

function d1(sql: string): unknown {
  const wrangler = join(import.meta.dirname, "..", "node_modules", "wrangler", "bin", "wrangler.js");
  const out = execFileSync(process.execPath, [wrangler, "d1", "execute", "glass-rea", "--remote", "--json", "--command", sql], { encoding: "utf8" });
  return (JSON.parse(out.slice(out.indexOf("["))) as { results: unknown[] }[]).at(-1)?.results ?? [];
}

function load(file: string) {
  return parseQuestionSet(JSON.parse(readFileSync(file, "utf8")));
}

const [command, arg] = process.argv.slice(2);
try {
  switch (command) {
    case "check": {
      const set = load(arg);
      console.log(`${set.id}: ${set.questions.length} questions, ready to publish.`);
      break;
    }
    case "publish": {
      const set = load(arg);
      d1(`INSERT INTO asks (id, published, definition) VALUES (${quote(set.id)}, ${quote(new Date().toISOString())}, ${quote(JSON.stringify(set))});`);
      console.log(`Published ${set.id}. Copies that check today will offer it.`);
      break;
    }
    case "close":
      if (!arg) throw new Error("Which set? npm run ask -- close <id>");
      d1(`UPDATE asks SET closed = ${quote(new Date().toISOString())} WHERE id = ${quote(arg)} AND closed IS NULL;`);
      console.log(`Closed ${arg}.`);
      break;
    case "list":
      console.table(d1("SELECT id, published, closed, (SELECT COUNT(*) FROM ask_answers a WHERE a.ask_id = asks.id) AS answers FROM asks ORDER BY published DESC;"));
      break;
    case "answers":
      if (!arg) throw new Error("Which set? npm run ask -- answers <id>");
      for (const row of d1(`SELECT created, version, channel, language, responses FROM ask_answers WHERE ask_id = ${quote(arg)} ORDER BY id DESC;`) as Record<string, string>[])
        console.log(JSON.stringify({ ...row, responses: JSON.parse(row.responses) }));
      break;
    default:
      throw new Error("Use check <file>, publish <file>, close <id>, list or answers <id>.");
  }
} catch (e) {
  console.error((e as Error).message);
  process.exitCode = 1;
}
