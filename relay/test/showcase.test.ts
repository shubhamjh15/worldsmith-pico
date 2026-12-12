// The bundled Showcase worlds ship inside the APK so judges can run Worldsmith with no keys or network.
// They must pass the same validator as live AI output, with zero repairs.
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync, readdirSync } from "node:fs";
import { join } from "node:path";
import { validateWorldSpec } from "../src/validate.ts";

const dir = join(import.meta.dirname, "..", "..", "unity", "Assets", "StreamingAssets", "Showcase");
const files = readdirSync(dir).filter((f) => f.endsWith(".json"));

test("there are three showcase worlds", () => {
  assert.equal(files.length, 3);
});

for (const file of files) {
  test(`showcase world ${file} validates with no repairs`, () => {
    const raw = JSON.parse(readFileSync(join(dir, file), "utf8"));
    const { value, issues } = validateWorldSpec(raw, raw.seed);
    assert.deepEqual(issues, []);
    assert.equal(value.structures.length, raw.structures.length);
    assert.equal(value.villagers.length, raw.villagers.length);
    const ids = new Set(value.structures.map((s) => s.id));
    for (const v of value.villagers) assert.ok(ids.has(v.home), `${v.id} lives in a real structure`);
  });
}
