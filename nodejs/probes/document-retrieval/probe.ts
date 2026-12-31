import { readFileSync } from "node:fs";

type Hit = { id: number; score: number };

function identifiers(text: string): string[] {
  return text.toUpperCase().match(/[A-Z]+-?\d+/g) ?? [];
}

function bigrams(text: string): string[] {
  return [...text.matchAll(/(?=(\p{Script=Han}{2}))/gu)].map(pair => pair[1]!);
}

// Local context-count embedding. These synthetic reference sentences share
// vocabulary with queries and sources but contain no identifiers or labels.
const contexts = [
  "检查冷却液", "温度过高会报警", "压力过低会报警", "给轴承补充润滑",
  "更换过滤器内的滤芯", "通道阻塞可能引起堵塞", "马达又称电机", "检查振动或抖动",
].map(sentence => new Set(bigrams(sentence)));

function vector(text: string): number[] {
  const words = bigrams(text);
  const counts = contexts.map(context => words.filter(word => context.has(word)).length);
  const norm = Math.hypot(...counts);
  return counts.map(count => norm ? count / norm : 0);
}

function rank(method: string, sources: string[], query: string): number[] {
  const required = identifiers(query);
  const matches = (text: string) =>
    required.length > 0 && required.every(code => identifiers(text).includes(code));

  function sorted(score: (text: string) => number): Hit[] {
    return sources.map((text, i) => ({ id: i + 1, score: score(text) }))
      .filter(hit => hit.score > 0)
      .sort((a, b) => b.score - a.score || a.id - b.id);
  }

  if (method === "exact") return sorted(text => Number(matches(text))).map(hit => hit.id);
  if (method === "lexical") {
    const words = new Set(bigrams(query));
    return sorted(text => bigrams(text).filter(word => words.has(word)).length).map(hit => hit.id);
  }
  if (method === "vector") {
    const queryVector = vector(query);
    return sorted(text => vector(text).reduce((score, x, i) => score + x * queryVector[i]!, 0))
      .map(hit => hit.id);
  }
  if (method === "hybrid") {
    const scores = new Map<number, number>();
    for (const channel of ["exact", "lexical", "vector"]) {
      rank(channel, sources, query).forEach((id, index) => {
        if (required.length && !matches(sources[id - 1]!)) return;
        scores.set(id, (scores.get(id) ?? 0) + 1 / (10 + index + 1));
      });
    }
    return [...scores].sort(([a, x], [b, y]) => y - x || a - b).map(([id]) => id);
  }
  throw new Error("unknown method");
}

const { sources, queries }: { sources: string[]; queries: string[] } =
  JSON.parse(readFileSync(0, "utf8"));
if (sources.length > 1000) {
  console.log(JSON.stringify({ error: "corpus_too_large" }));
  process.exit(0);
}
const start = performance.now();
const rankings = queries.map(q => rank(process.argv[2]!, sources, q));
console.log(JSON.stringify({
  rankings, ms: performance.now() - start, peakMiB: process.resourceUsage().maxRSS / 1024,
}));
