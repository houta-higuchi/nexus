import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { test } from "node:test";

// Synthetic, authorized current versions only. Each query has one relevant source.
const sources = [
  "MX-100 E001 冷却液温度过高",
  "MX-10 E0010 冷却液压力过低",
  "MX-10 E001 冷却液温度过高",
  "MX-10 E002 轴承润滑不足",
  "MX-11 E003 滤芯堵塞",
  "MX-12 E004 电机振动",
];
const questions: [string, number][] = [
  ["MX-10 E001 冷却液", 3],
  ["MX-100 E001 温度", 1],
  ["MX-10 E0010", 2],
  ["轴承润滑", 4],
  ["过滤器阻塞", 5],
  ["马达抖动", 6],
  ["MX-10 轴承", 4],
];

function benchmark(method: string) {
  const input = JSON.stringify({ sources, queries: questions.map(([q]) => q) });
  const result = JSON.parse(execFileSync(process.execPath, ["dist/probe.js", method], {
    input, encoding: "utf8", timeout: 10000,
  }));
  const rankings: number[][] = result.rankings;
  assert.equal(rankings.length, questions.length);
  assert.ok(result.ms > 0 && result.peakMiB > 0);
  const ranks = rankings.map((ids, i) => {
    const position = ids.indexOf(questions[i]![1]);
    return position === -1 ? null : position + 1;
  });
  const hits = ranks.filter(rank => rank === 1 || rank === 2).length;
  const returned = rankings.flatMap(ids => ids.slice(0, 2)).length;
  const metrics = {
    method, ranks, recallAt2: hits / questions.length, falseHits: returned - hits,
    precisionAt2: returned ? hits / returned : 0, ...result,
  };
  console.log(JSON.stringify(metrics));
  return metrics;
}

test("exact codes distinguish MX-10 / MX-100 and E001 / E0010", () => {
  const result = benchmark("exact");
  assert.deepEqual(result.rankings, [[3], [1], [2], [], [], [], [2, 3, 4]]);
  assert.equal(result.recallAt2, 3 / 7);
  assert.equal(result.falseHits, 2);
});

test("Chinese bigrams find literal terms and expose ambiguous model numbers", () => {
  const result = benchmark("lexical");
  assert.deepEqual(result.ranks, [3, 1, null, 1, null, null, 1]);
  assert.equal(result.falseHits, 3);
});

test("context vectors recover synonym sources while missing pure codes", () => {
  const result = benchmark("vector");
  assert.deepEqual(result.ranks.slice(2), [null, 1, 1, 1, 1]);
  assert.deepEqual(result.rankings[0], [1, 2, 3]);
});

test("hybrid keeps exact constraints and matches synonyms without explicit codes", () => {
  const result = benchmark("hybrid");
  assert.deepEqual(result.rankings, [[3], [1], [2], [4], [5], [6], [4, 2, 3]]);
  assert.equal(result.recallAt2, 1);
  assert.equal(result.falseHits, 1);
});

test("excessive candidate count returns a distinct failure before ranking", () => {
  const input = JSON.stringify({ sources: Array(1001).fill("E001"), queries: ["E001"] });
  const result = JSON.parse(execFileSync(process.execPath, ["dist/probe.js", "hybrid"], {
    input, encoding: "utf8", timeout: 10000,
  }));
  assert.deepEqual(result, { error: "corpus_too_large" });
});
