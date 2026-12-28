import assert from "node:assert/strict";
import { readFileSync } from "node:fs";

const root = "Backend/RECONRecoveryCoordinator/";
const program = readFileSync(root + "Program.cs", "utf8");
const compose = readFileSync(root + "compose.yaml", "utf8");
const envExample = readFileSync(root + ".env.example", "utf8");
const schema = readFileSync(root + "schema.sql", "utf8");
const readme = readFileSync(root + "README.md", "utf8");
const deploymentRunbook = readFileSync("Documentation/RECON_RECOVERY_DEPLOYMENT_RUNBOOK.md", "utf8");

const requiredEnvironment = [
  "DATABASE_CONNECTION_STRING",
  "RECON_SERVER_API_TOKEN",
  "RECON_RECOVERY_LOOKUP_API_TOKEN",
  "RECON_MATCHMAKING_API_TOKEN",
  "RECON_MATCHMAKING_RECONCILIATION_TOKEN",
  "RECON_EDGEGAP_JOURNAL_API_TOKEN",
  "RECON_EDGEGAP_RECONCILIATION_TOKEN",
  "EDGEGAP_API_TOKEN",
  "EDGEGAP_APPLICATION",
  "EDGEGAP_VERSION",
  "RECON_CHECKPOINT_API_URL",
  "RECON_ADMISSION_HMAC_SECRET",
  "UNITY_PROJECT_ID",
  "UNITY_SERVICE_ACCOUNT_KEY_ID",
  "UNITY_SERVICE_ACCOUNT_SECRET"
];

for (const name of requiredEnvironment) {
  assert.ok(program.includes('Required("' + name + '")') ||
    program.includes('GetEnvironmentVariable("' + name + '")'),
    "Coordinator must declare required configuration " + name);
  assert.ok(compose.includes(name + ":"), "Compose must pass " + name + " into the coordinator");
  if (name !== "DATABASE_CONNECTION_STRING")
    assert.ok(envExample.includes(name + "="), ".env.example must document " + name);
}

for (const token of [
  "RECON_SERVER_API_TOKEN",
  "RECON_RECOVERY_LOOKUP_API_TOKEN",
  "RECON_MATCHMAKING_API_TOKEN",
  "RECON_MATCHMAKING_RECONCILIATION_TOKEN",
  "RECON_EDGEGAP_JOURNAL_API_TOKEN",
  "RECON_EDGEGAP_RECONCILIATION_TOKEN"
]) {
  assert.ok(compose.includes(token + ": ${" + token + ":?"), "Compose must fail closed when " + token + " is absent");
}
assert.match(program, /apiTokens\.Distinct\(StringComparer\.Ordinal\)\.Count\(\) != apiTokens\.Length/,
  "All six API tokens must be unique");
assert.match(program, /apiTokens\.Any\(token => Encoding\.UTF8\.GetByteCount\(token\) < 32\)/,
  "All six API tokens must be at least 32 UTF-8 bytes");
assert.ok(envExample.includes("POSTGRES_PASSWORD="), ".env.example must define the PostgreSQL password");
assert.match(compose, /recon-postgres:\n/,
  "PostgreSQL data must persist in a named volume");
assert.match(compose, /expose:\n\s+- "8080"/,
  "Coordinator HTTP port must remain private to the Compose network");
assert.doesNotMatch(compose, /ports:\n\s+- ["']?8080:/,
  "Do not publish coordinator plaintext HTTP directly to the host");
for (const migration of [
  "002_matchmaking_reconciliation.sql",
  "003_edgegap_allocation_journal.sql",
  "004_match_completion_and_edgegap_cleanup.sql",
  "005_match_participant_results.sql",
  "006_persistent_leaderboards.sql",
  "007_player_profiles.sql",
  "008_account_progression.sql",
  "009_player_achievements.sql",
  "010_cosmetic_inventory.sql"
]) {
  assert.ok(readme.includes(migration), "Deployment runbook must document " + migration);
  assert.ok(schema.length > 0, "Current schema must be present");
}
assert.match(readme, /There is no separate S3\/object-storage adapter/,
  "Checkpoint storage must be described accurately");
assert.ok(program.includes('app.MapGet("/healthz"'),
  "Liveness endpoint must remain available independently of database readiness");
assert.ok(program.includes('app.MapGet("/readyz"') &&
  program.includes("OpenConnectionAsync") &&
  program.includes("SELECT 1") &&
  program.includes("Status503ServiceUnavailable"),
  "Readiness must verify PostgreSQL connectivity and return 503 when unavailable");
assert.ok(!readme.includes("does not yet terminate a fenced old Edgegap deployment") &&
  readme.includes("Fenced old deployments are queued for Edgegap stop"),
  "Recovery README must reflect the implemented durable old-deployment stop queue");
assert.ok(readme.includes("coordinator's Edgegap management token") && readme.includes("that token must be different from the coordinator token"),
  "Coordinator README must distinguish coordinator and Cloud Code Edgegap credentials");
assert.ok(deploymentRunbook.includes("Coordinator `EDGEGAP_API_TOKEN`") &&
  deploymentRunbook.includes("Cloud Code `EDGEGAP_API_TOKEN`") &&
  deploymentRunbook.includes("must be separate tokens"),
  "Deployment runbook must keep initial-allocation and recovery Edgegap credentials separate");

assert.ok(program.includes('app.MapPost("/v1/matches/{matchId}/participants"') &&
  program.includes("CryptographicOperations") && program.includes("payloadHash") &&
  program.includes("ActiveGeneration != generation"),
  "Participant result submission must be authenticated, hashed and generation-fenced");
assert.ok(program.includes('app.MapGet("/v1/leaderboards/{category}"') &&
  program.includes('category is not ("solo" or "duo" or "squad")') &&
  program.includes("config.LookupToken") && program.includes("r.completed_at_utc") &&
  program.includes("group_size BETWEEN 3 AND 4") &&
  program.includes("ORDER BY victories DESC, average_placement ASC, total_kills DESC"),
  "Seasonal leaderboards must use completed server results and deterministic ranking");
assert.ok(schema.includes("ix_recon_leaderboard_match_squad"),
  "Fresh schema must include leaderboard aggregation index");
assert.ok(program.includes('app.MapGet("/v1/players/{playerId}/matches"') &&
  program.includes("config.LookupToken") && program.includes("recon_match_participant_results"),
  "Player match history must be a service-authenticated query over durable participant records");
assert.ok(schema.includes("recon_match_participant_batches") &&
  schema.includes("recon_match_participant_results") &&
  schema.includes("ux_recon_match_participant_network"),
  "Fresh database schema must include idempotent participant batches and unique player/network identities");

console.log("RECON recovery deployment configuration contract checks passed.");

assert.ok(program.includes('app.MapGet("/v1/profiles/{playerId}"') &&
  program.includes('app.MapGet("/v1/usernames/{username}/availability"') &&
  program.includes('app.MapPost("/v1/profiles/{playerId}/username"') &&
  program.includes("ValidUsername") && program.includes("config.LookupToken"),
  "Profile read, callsign availability and claim routes must be service-authenticated and validated");
assert.ok(schema.includes("recon_player_profiles") &&
  schema.includes("username_normalized varchar(16) NOT NULL UNIQUE"),
  "Fresh schema must enforce case-insensitive unique account callsigns");

assert.ok(program.includes("AwardMatchProgressionAsync") && program.includes("progressionAwardsApplied") &&
  program.includes("participantGate") && program.includes("The authoritative participant batch is missing") &&
  program.includes("ON CONFLICT(match_id,environment_id,player_id) DO NOTHING"),
  "Match completion must require a matching authoritative participant batch and award XP idempotently");
assert.ok(program.includes("AccountLevelForXp") && program.includes("XpThresholdForLevel") &&
  program.includes("xpIntoLevel") && program.includes("xpForNextLevel"),
  "Profile reads must expose server-derived account level and XP progress");
assert.ok(schema.includes("recon_player_progression") && schema.includes("recon_player_progression_awards") &&
  schema.includes("PRIMARY KEY (match_id, environment_id, player_id)"),
  "Fresh schema must include persistent progression totals and unique per-match XP ledger");

assert.ok(program.includes('app.MapGet("/v1/profiles/{playerId}/achievements"') && program.includes("UpdateAchievementAsync") &&
 program.includes("combat_veteran") && program.includes("confirmed_eliminations") && program.includes("battle_champion") && program.includes("damage_dealer"),
 "Verified match results must update persistent career achievements and medals");
assert.ok(program.includes('app.MapGet("/v1/profiles/{playerId}/cosmetics"') &&
 program.includes('app.MapPost("/v1/profiles/{playerId}/cosmetics/{itemId}/equip"') &&
 program.includes("recon_player_equipped_cosmetics") && program.includes("recon_player_cosmetics"),
 "Cosmetic inventory and equip routes must be service-authenticated");
assert.ok(program.includes("INSERT INTO recon_player_cosmetics") && program.includes("required_level<=@l") &&
 schema.includes("recon_player_achievements") && schema.includes("recon_cosmetic_catalog"),
 "Level grants and achievement/cosmetic tables must exist");

const cosmeticRouteAt = program.indexOf('/v1/matches/{matchId}/cosmetic-loadouts');
assert.ok(cosmeticRouteAt >= 0, "Trusted match cosmetic loadout endpoint must exist");
const cosmeticRoute = program.slice(cosmeticRouteAt, cosmeticRouteAt + 4200);
assert.match(cosmeticRoute, /Auth\(request,\s*config\.ServerToken\)/);
assert.match(cosmeticRoute, /ActiveGeneration\s*!=\s*generation/);
assert.match(cosmeticRoute, /ActiveInstanceId,\s*instanceId/);
assert.match(cosmeticRoute, /recon_player_equipped_cosmetics/);

assert.match(program.slice(cosmeticRouteAt, cosmeticRouteAt + 4200), /match is null && generation\s*!=\s*1/);
