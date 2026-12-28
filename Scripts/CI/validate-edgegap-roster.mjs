import assert from "node:assert/strict";
import { readFileSync } from "node:fs";

const source = readFileSync("CloudCode/RECONEdgegapAllocator/RECONEdgegapAllocator.cs", "utf8");
const start = source.indexOf("private static bool TryExtractPublicPlayerIps(");
const end = source.indexOf("private static bool IsPublicIpv4(", start);
assert.ok(start >= 0 && end > start, "Complete-roster parser and public IPv4 validator must remain separate helpers");
const parser = source.slice(start, end);
assert.match(parser, /players\.GetArrayLength\(\) == 0/, "An empty Matchmaker roster must fail closed");
assert.match(parser, /players\.GetArrayLength\(\) > MaxPlayers/, "Roster size must be bounded before any Edgegap deployment");
assert.match(parser, /player\.TryGetProperty\("CustomData"/, "Every Matchmaker player must provide custom placement data");
assert.match(parser, /!custom\.TryGetProperty\("player_ip"/, "A missing per-player placement hint must fail the complete roster");
assert.match(parser, /playerIps\.Clear\(\);\s*return false;/, "A single invalid player must invalidate the entire placement roster");
assert.match(parser, /playerIps\.Add\(ip\)/, "The allocator must preserve one placement entry per matched player");
assert.doesNotMatch(parser, /HashSet/, "Player placement entries must not be deduplicated by shared public IP");
const validator = source.slice(end, source.indexOf("private static string SafeTag", end));
for (const fragment of [
  "b[0] == 100 && b[1] >= 64 && b[1] <= 127",
  "b[0] == 192 && b[1] == 0 && b[2] == 0",
  "b[0] == 198 && (b[1] == 18 || b[1] == 19)",
  "b[0] == 198 && b[1] == 51 && b[2] == 100",
  "b[0] == 203 && b[1] == 0 && b[2] == 113",
  "b[0] >= 224"
]) assert.ok(validator.includes(fragment), "Public IPv4 validator must reject reserved range: " + fragment);
assert.match(source, /playerIps\.Select\(ip => ip\.ToString\(\)\)\.OrderBy/,
  "Roster hashing must use a stable sorted representation while retaining repeated IP entries");
console.log("RECON Edgegap complete-roster and placement-hint contract checks passed.");
