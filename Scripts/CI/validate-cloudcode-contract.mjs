// Static contract guard for the Unity client and trusted Cloud Code entry point.
// Includes active-match reconnect, lease, snapshot, and safe-restore invariants.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";

const cloudCodePath = "CloudCode/RECONMatchmaking/RECONPartyMatchmaking.js";
const clientPath = "Assets/Scripts/RECON/RECONMatchmakingClient.cs";
const manifestPath = "Packages/manifest.json";

const cloudCode = readFileSync(cloudCodePath, "utf8");
const client = readFileSync(clientPath, "utf8");
const manifest = JSON.parse(readFileSync(manifestPath, "utf8"));

assert.equal(typeof manifest.dependencies, "object", "Unity manifest must contain dependencies");
for (const packageName of [
  "com.unity.netcode",
  "com.unity.ugui",
  "com.unity.services.multiplayer",
  "com.unity.services.cloudcode"
]) {
  assert.equal(typeof manifest.dependencies[packageName], "string",
    `Unity package dependency missing or unpinned: ${packageName}`);
}

assert.match(cloudCode, /module\.exports\.params\s*=\s*\{/,
  "Cloud Code script must export its parameter schema");
assert.match(cloudCode, /action:\s*\{\s*type:\s*"String",\s*required:\s*true\s*\}/,
  "Cloud Code action must be a required String");
assert.match(cloudCode, /partySessionId:\s*\{\s*type:\s*"String",\s*required:\s*true\s*\}/,
  "Cloud Code partySessionId must be a required String");

for (const action of ["start", "status", "cancel"]) {
  assert.ok(cloudCode.includes(`case "${action}":`),
    `Cloud Code dispatcher is missing action: ${action}`);
  assert.ok(client.includes(`{ "action", "${action}" }`),
    `Unity client is missing request action: ${action}`);
}

assert.match(client, /cloudCodeScriptName\s*=\s*"RECONPartyMatchmaking"/,
  "Unity client script name must match the deployed Cloud Code script");
assert.match(cloudCode, /return \{ accepted: true, alreadySearching: false, ticketId, queueName: QUEUE_NAME, partySize:/,
  "Cloud Code start response no longer matches the Unity start response contract");
assert.match(cloudCode, /return \{ searching: true, ticketId: reservation\.ticketId, ticketStatus: status\.data \}/,
  "Cloud Code status response no longer matches the Unity status response contract");

for (const action of ["reserve", "begin", "complete", "reject", "uncertain", "status", "release"]) {
  assert.ok(cloudCode.includes(`callReservationCoordinator("${action}"`),
    `Cloud Code reservation flow is missing coordinator action: ${action}`);
}

assert.ok(cloudCode.includes("RECON_MATCHMAKING_API_URL"));
assert.ok(cloudCode.includes("RECON_MATCHMAKING_API_TOKEN"));

assert.match(cloudCode, /function publicIpv4PlacementHint\(value\)/,
  "Cloud Code must validate per-player placement IP hints");
assert.match(cloudCode, /propertyValue\(player\.data, "recon_placement_ip"\)/,
  "Cloud Code must read each player's own Lobby placement hint");
assert.match(cloudCode, /player_ip:\s*playerIp/,
  "Matchmaker player custom data must carry the validated player_ip hint");
assert.match(cloudCode, /client-controlled and spoofable/,
  "Placement hints must remain explicitly documented as untrusted");



const placementProvider = readFileSync(
  "Assets/Scripts/RECON/Networking/RECONPlacementHintProvider.cs", "utf8");
const placementBridge = readFileSync(
  "Assets/Scripts/RECON/RECONMultiplayerServicesBridge.cs", "utf8");
const placementHud = readFileSync(
  "Assets/Scripts/RECON/RECONLobbyHUD.cs", "utf8");
assert.match(placementProvider, /GetPlacementIPv4Async\(bool playerConsented\)/,
  "Placement hint collection must require explicit player consent");
assert.match(placementProvider, /uri\.Scheme != Uri\.UriSchemeHttps/,
  "Placement hint endpoint must require HTTPS");
assert.match(placementProvider, /TryParsePublicIPv4/,
  "Placement hint provider must validate public IPv4 syntax");
assert.match(placementProvider, /client-controlled and spoofable/,
  "Placement hint provider must prohibit identity/admission use");
assert.match(placementBridge, /SetLocalPlacementConsentAsync\(bool consent\)/,
  "Party bridge must expose explicit placement consent");
assert.match(placementBridge, /GetPlacementIPv4Async\(true\)/,
  "Placement IP may only be collected through the consent-gated provider");
assert.match(placementBridge, /recon_placement_ip[\s\S]*VisibilityOptions\.Private/,
  "Placement IP must be stored as private player data");
assert.match(placementBridge, /ClearLocalPlacementHintPropertyAsync\(true\)/,
  "Withdrawing consent must clear the hint and reset readiness");
assert.match(placementHud, /ALLOW SERVER PLACEMENT/,
  "Lobby must present an explicit placement-consent control");
assert.match(placementHud, /WITHDRAW PLACEMENT CONSENT/,
  "Lobby must allow placement consent withdrawal");

const matchmakingClient = readFileSync("Assets/Scripts/RECON/RECONMatchmakingClient.cs", "utf8");
const admissionModule = readFileSync("CloudCode/RECONMatchmaking/RECONAdmissionCredentialModule.cs", "utf8");
assert.match(matchmakingClient, /ClearMatchAssignmentAsync\(\)\)[\s\S]*previous party server assignment could not be cleared/,
  "A stale party assignment must be cleared before a new matchmaking search");
assert.match(matchmakingClient, /TryParsePublicIPv4\(assignment\.ip/,
  "Matchmaker assignment must be validated as public IPv4 before publication");
assert.match(matchmakingClient, /TryParsePublicIPv4\(recovery\.ip/,
  "Recovery endpoint must be validated as public IPv4 before connection");
assert.match(matchmakingClient, /Generation = verification\.serverGeneration/,
  "Connection handoff must use the live server generation returned by Cloud Code");
const partyBridge = readFileSync("Assets/Scripts/RECON/RECONMultiplayerServicesBridge.cs", "utf8");
assert.match(partyBridge, /TryParsePublicIPv4\(serverIp/,
  "Only public IPv4 addresses may be published as party server endpoints");
assert.match(partyBridge, /TryParsePublicIPv4\(ip/,
  "Party session endpoints must be validated before notifying clients");
assert.match(partyBridge, /alreadyPublished[\s\S]*existingPhase\.Value, "assigned"/,
  "Retrying the same endpoint publication must be idempotent and avoid redundant session writes");
assert.match(partyBridge, /TryGetValue\(MatchPhasePropertyKey, out var phaseProperty\)[\s\S]*phaseProperty\.Value, "assigned"[\s\S]*lastPublishedAssignmentKey = string\.Empty/,
  "Cached endpoint properties must never be emitted unless the party phase is assigned");
assert.match(readFileSync("CloudCode/RECONMatchmaking/RECONPartyMatchmaking.js", "utf8"),
  /case "verifyAssignment":[\s\S]*verifyPartyAssignment/ ,
  "Cloud Code must expose authenticated party assignment verification");
assert.match(readFileSync("CloudCode/RECONMatchmaking/RECONPartyMatchmaking.js", "utf8"),
  /ticketsApi\.getTicketStatus\(reservation\.ticketId, hostPlayerId\)/,
  "Assignment verification must read the host-owned group ticket from trusted Matchmaker status");
const partyMatchmakingCode = readFileSync("CloudCode/RECONMatchmaking/RECONPartyMatchmaking.js", "utf8");
assert.match(partyMatchmakingCode, /getLiveMatchAssignment\(params\.matchId, identity\.environmentId, secretManager\)/,
  "A Matchmaker Found result must be checked against the recovery coordinator before it is trusted");
assert.match(partyMatchmakingCode, /RECON_RECOVERY_LOOKUP_API_TOKEN[\s\S]*RECON_CHECKPOINT_API_URL[\s\S]*data\.status !== "active"/,
  "Assignment verification must require a live coordinator status and configured read-only credentials");
assert.match(matchmakingClient, /verification\.serverGeneration[\s\S]*verification\.serverIp[\s\S]*verification\.serverPort/,
  "The client must connect using the live generation and endpoint returned by Cloud Code");
assert.match(matchmakingClient, /Waiting for the dedicated server to become healthy/,
  "The client must wait for initial server heartbeat rather than treating Matchmaker Found as liveness");
assert.doesNotMatch(matchmakingClient, /Generation = assignment\.Generation/,
  "The connection generation must come from the live server coordinator, not the party's stale endpoint hint");
assert.match(matchmakingClient, /action", "verifyAssignment"/,
  "Client must verify a party endpoint against Matchmaker before connecting");
assert.match(matchmakingClient, /verifiedStatus\.matchId, assignment\.MatchId/,
  "Verified Matchmaker match ID must match the party assignment event");
const connectionManager = readFileSync("Assets/Scripts/RECON/RECONMatchConnectionManager.cs", "utf8");
assert.match(connectionManager, /TryParsePublicIPv4\(assignment\.ServerIp/,
  "Netcode connection manager must reject non-public IPv4 endpoints");

assert.ok(admissionModule.includes("recon-admission-v2|") && admissionModule.includes("liveAssignment.generation") && admissionModule.includes("version = 2"),
  "Cloud Code credentials must be signed for the coordinator's current live server generation");
assert.ok(admissionModule.includes("FetchActiveAssignmentAsync") && admissionModule.includes('assignment.status != "active"'),
  "Credential issuance must fail closed unless the coordinator reports an active generation");
const connectionApproval = readFileSync("Assets/RECON/Entities/RECONConnectionApprovalSystems.cs", "utf8");
assert.ok(connectionApproval.includes("RECON_SERVER_GENERATION") && connectionApproval.includes("IsValid(secret, matchId, serverGeneration"),
  "The dedicated server must validate credentials against its own configured generation");
assert.ok(connectionApproval.includes("recon-admission-v2|") && connectionApproval.includes("serverGeneration"),
  "The server verifier must reject credentials signed for a different generation");
assert.ok(connectionApproval.includes("PendingConnectionEntity") && connectionApproval.includes("pendingConnectionAlive"),
  "A player roster slot must be reserved to its in-flight approved connection to block duplicate admission");
assert.ok(connectionApproval.includes("MaximumInitialAdmissionFailures") && connectionApproval.includes("entry.InitialAdmissionFailures"),
  "Initial pre-spawn admission failures must have a bounded retry budget");
const admissionAuthoring = readFileSync("Assets/RECON/Entities/RECONMatchAdmissionAuthoring.cs", "utf8");
assert.ok(admissionAuthoring.includes("PendingConnectionEntity") && admissionAuthoring.includes("InitialAdmissionFailures"),
  "Trusted roster entries must track pending connection reservation and bounded initial failures");
const reconnectLease = readFileSync("Assets/RECON/Entities/RECONServerReconnectLeaseSystem.cs", "utf8");
assert.ok(reconnectLease.includes("entry.PendingConnectionEntity = Entity.Null") && reconnectLease.includes("entry.InitialAdmissionFailures++"),
  "Timed-out initial approvals must release their slot and consume a bounded failure attempt");
const playerSpawnSystems = readFileSync("Assets/RECON/Entities/RECONPlayerSpawnSystems.cs", "utf8");
assert.ok(playerSpawnSystems.includes("entry.PendingConnectionEntity = Entity.Null") && playerSpawnSystems.includes("entry.InitialAdmissionFailures = 0"),
  "Successful spawn must convert the reserved roster slot into the player's permanent match slot");
assert.ok(connectionManager.includes("credential.version != 2") && connectionManager.includes("credential.generation") && connectionManager.includes("credential.ip") && connectionManager.includes("credential.port"),
  "The client must validate the generation-bound response and use its authoritative endpoint");
assert.ok(connectionManager.includes("Generation = credential.generation"),
  "Reconnect must refresh its cached assignment after a replacement generation is promoted");


const activeMatchReconnectLease = readFileSync(
  "Assets/RECON/Entities/RECONServerReconnectLeaseSystem.cs", "utf8");
assert.ok(activeMatchReconnectLease.includes("RecoveryWasEliminated") && activeMatchReconnectLease.includes("entry.IsAdmitted = false"),
  "Reconnect lease expiry must permanently eliminate the disconnected roster participant");
const activeMatchLifecycle = readFileSync(
  "Assets/RECON/Entities/RECONServerBattleRoyaleMatchSystem.cs", "utf8");
assert.ok(activeMatchLifecycle.includes("entry.NetworkId == 0 && entry.HasEverSpawned") &&
  activeMatchLifecycle.includes("entry.IsAdmitted && !entry.RecoveryWasEliminated"),
  "A living disconnected participant must remain in the survivor count while their reconnect lease is open");
assert.ok(activeMatchLifecycle.includes("soleSurvivorIsDisconnected") &&
  activeMatchLifecycle.includes("!soleSurvivorIsDisconnected"),
  "A disconnected sole survivor must not produce a false winner with NetworkId zero");
const recoverySnapshot = readFileSync(
  "Assets/RECON/Entities/RECONServerPlayerRecoverySnapshotSystem.cs", "utf8");
const playerSpawn = readFileSync(
  "Assets/RECON/Entities/RECONPlayerSpawnSystems.cs", "utf8");
assert.match(connectionManager, /automaticReconnectEnabled/);
assert.match(connectionManager, /ScheduleAutomaticReconnect\(\)/,
  "Unexpected active-match transport loss must enter the bounded reconnect flow");
assert.match(connectionManager, /ConnectToAssignmentAsync\(lastAssignment\)/,
  "Reconnect must reuse only the saved, verified match assignment");
assert.match(connectionManager, /if \(!automaticReconnectEnabled \|\| intentionalDisconnect \|\|[\s\S]*lastAssignment == null/,
  "Initial admission failures and post-connect losses must both enter the bounded retry path");
assert.match(connectionManager, /if \(intentionalDisconnect \|\| lastAssignment == null\)/,
  "Initial-join retries must not be cancelled merely because the player has not connected yet");
assert.match(connectionManager, /Server is not ready yet\. Retrying secure match admission/,
  "Initial join retries must communicate server startup/recovery waiting state");
assert.match(connectionManager, /hasConnectedThisMatch = true;\s*automaticReconnectAttempts = 0;/,
  "A successful connection must reset the bounded retry counter");
assert.match(connectionManager, /CallModuleEndpointAsync<RECONAdmissionCredentialResponse>/,
  "Every reconnect must claim a fresh admission credential from Cloud Code");
assert.match(connectionManager, /maximumAutomaticReconnectAttempts, 0, 2/,
  "Client reconnect attempts must remain bounded by the server's two-attempt lease policy");
assert.match(connectionManager, /DisconnectFromMatch\(\)[\s\S]*intentionalDisconnect = true[\s\S]*lastAssignment = null/,
  "Intentional match exit must suppress automatic reconnect and clear the assignment");
assert.match(matchmakingClient, /ActiveMatchHintKeyPrefix[\s\S]*PlayerPrefs\.SetString[\s\S]*PlayerPrefs\.Save\(\)/,
  "The client must persist only a local active-match ID hint after trusted assignment verification");
assert.match(matchmakingClient, /TryRecoverSavedActiveMatchAsync\(\)[\s\S]*GetActiveMatchHintKey[\s\S]*RecoverMatchServerAsync\(\)/,
  "App startup must attempt authenticated recovery using the saved match ID hint");
const activeMatchPersistenceStart = matchmakingClient.indexOf("private void SaveActiveMatchHint(");
const activeMatchPersistenceEnd = matchmakingClient.indexOf("private void ClearSavedActiveMatchHint(", activeMatchPersistenceStart);
assert.ok(activeMatchPersistenceStart >= 0 && activeMatchPersistenceEnd > activeMatchPersistenceStart,
  "Active-match hint persistence helpers must remain explicit and separately reviewable");
const activeMatchPersistence = matchmakingClient.slice(activeMatchPersistenceStart, activeMatchPersistenceEnd);
assert.match(activeMatchPersistence, /PlayerPrefs\.SetString\(GetActiveMatchHintKey\(activeMatchHintPlayerId\), matchId\)/,
  "Only the verified match ID may be persisted as the app-restart hint");
assert.doesNotMatch(activeMatchPersistence, /ServerIp|ExternalUdpPort|credential/i,
  "Server endpoints and admission credentials must never be persisted in PlayerPrefs");
assert.match(admissionModule, /GetMatchRecoveryAssignment[\s\S]*context\.PlayerId[\s\S]*callerMatches != 1[\s\S]*recovery-assignment/,
  "Cloud Code must verify the authenticated player is exactly once in the Matchmaker roster before recovery lookup");
assert.match(matchmakingClient, /GetMatchRecoveryAssignment/,
  "App-restart recovery must use the authenticated Cloud Code recovery lookup");
assert.match(matchmakingClient, /SaveActiveMatchHint\(trustedAssignment\.MatchId\)/,
  "Only a Matchmaker-verified assignment may be persisted as an active-match hint");
assert.match(matchmakingClient, /PrepareForPartyReturn\(\)[\s\S]*ClearSavedActiveMatchHint\(\)/,
  "Explicit party return must clear the saved active-match hint");
assert.match(matchmakingClient, /status, "closed"[\s\S]*ClearSavedActiveMatchHint\(\)/,
  "A confirmed closed match must clear the saved active-match hint");

assert.match(connectionManager, /OnReconnectExhausted/,
  "Reconnect exhaustion must expose a UI integration event");
assert.match(reconnectLease, /ReconnectGraceSeconds = 60/);
assert.match(reconnectLease, /MaximumReconnectAttempts = 2/);
assert.match(reconnectLease, /entry\.ReconnectAttempts > MaximumReconnectAttempts/,
  "Server must enforce the reconnect-attempt ceiling");
assert.match(recoverySnapshot, /entry\.RecoverySnapshot = new RECONPlayerRecoverySnapshot/,
  "Server must snapshot authoritative player state");
assert.match(playerSpawn, /approved\.RestoreRecovery[\s\S]*TryFindSafeTransform/,
  "Reconnect snapshot must pass server-side safe-position validation before restore");
assert.match(playerSpawn, /ecb\.SetComponent\(player, recovery\.Vitals\)/,
  "Server must restore recovered gameplay state rather than accept client state");

assert.match(matchmakingClient, /IsRecoveringSavedActiveMatch/);
assert.match(matchmakingClient, /HasSavedActiveMatchHint/);
const reconnectHud = readFileSync("Assets/Scripts/RECON/RECONMatchReconnectHUD.cs", "utf8");
const postMatchReturn = readFileSync("Assets/Scripts/RECON/RECONPostMatchReturnCoordinator.cs", "utf8");
assert.match(connectionManager, /HasReconnectableMatch/);
assert.match(connectionManager, /MaximumAutomaticReconnectAttempts/);
assert.match(connectionManager, /AutomaticReconnectEnabled/);
assert.match(reconnectHud, /OnStateChanged \+= HandleStateChanged/);
assert.match(reconnectHud, /OnStateChanged \+= HandleMatchmakingStateChanged/);
assert.match(reconnectHud, /PREVIOUS MATCH RECOVERY/);
assert.match(reconnectHud, /RETRY RECOVERY/);
assert.match(reconnectHud, /TryRecoverSavedActiveMatchAsync\(\)/);
assert.match(reconnectHud, /CanReturnToParty/);
assert.match(postMatchReturn, /CanReturnToParty/);
assert.match(reconnectHud, /OnReconnectAttemptStarted \+= HandleAttemptStarted/);
assert.match(reconnectHud, /OnReconnectExhausted \+= HandleReconnectExhausted/);
assert.match(reconnectHud, /AutomaticReconnectAttempts >=[\s\S]*MaximumAutomaticReconnectAttempts/,
  "Reconnect HUD must respect the configured server-aligned retry ceiling");
assert.match(reconnectHud, /ReturnToPartyFromReconnect\(\)/,
  "Reconnect exit must invoke the shared party return flow");
assert.match(reconnectHud, /OnReturnFailed \+= HandleReturnFailed/);
assert.match(reconnectHud, /OnReturnToPartyPrepared \+= HandleReturnPrepared/);
assert.match(postMatchReturn, /ReturnToPartyFromReconnect\(\)/);
assert.match(postMatchReturn, /PrepareForPartyReturn\(\)[\s\S]*DisconnectFromMatch\(\)/,
  "Party return must intentionally stop local match reconnect before disconnecting");
assert.match(postMatchReturn, /reconnectHud\.HideOverlay\(\)/,
  "Reconnect overlay must close only after party return succeeds");
assert.match(postMatchReturn, /MarkLocalPostMatchReturnedAsync\(\)/,
  "Reconnect exit must record the player's return in the existing party session");

const lobbyManager = readFileSync("Assets/Scripts/RECON/RECONLobbyManager.cs", "utf8");
const lobbyHud = readFileSync("Assets/Scripts/RECON/RECONLobbyHUD.cs", "utf8");
const postMatchBridge = readFileSync("Assets/Scripts/RECON/RECONMultiplayerServicesBridge.cs", "utf8");
assert.match(postMatchBridge, /recon_returned[\s\S]*VisibilityOptions\.Member/,
  "Each party member's post-match return marker must be member-visible");
assert.match(postMatchBridge, /HasReturnedFromMatch/,
  "Party roster must expose each member's return state");
assert.match(postMatchBridge, /OnSessionHostChanged[\s\S]*PublishPartyRoster\(\)[\s\S]*PublishPartySettings\(\)[\s\S]*PublishMatchAssignment\(\)/,
  "Host migration must refresh roster, settings, and current match assignment");
assert.match(postMatchBridge, /lastPublishedAssignmentKey = string\.Empty/,
  "Leaving or being removed from a party must reset assignment de-duplication");
assert.match(postMatchBridge, /TryClearMatchAssignmentAfterPartyReturnAsync/,
  "The current party host must reconcile the all-members-returned state");

assert.match(postMatchBridge, /MatchPhasePropertyKey = "recon_match_phase"/,
  "Party match phase must use a dedicated member-visible session property");
assert.match(postMatchBridge, /PublishMatchPhaseAsync[\s\S]*currentSession\.IsHost[\s\S]*reconciling/,
  "Only the party host may publish bounded matchmaking coordination phases");
assert.match(postMatchBridge, /PublishMatchPhase\(\)[\s\S]*OnPartyMatchPhaseChanged/,
  "Party members must receive match-phase updates from session properties");
assert.match(postMatchBridge, /Generation = 1/,
  "The initial Matchmaker assignment must use the coordinator's first server generation");
assert.match(matchmakingClient, /OnPartyMatchPhaseChanged \+= HandlePartyMatchPhaseChanged/,
  "Each party client must subscribe to synchronized matchmaking phase changes");
assert.match(matchmakingClient, /lobbyManager\.State == RECONLobbyState\.InParty[\s\S]*SetMatchFound\(\)[\s\S]*SetConnecting\(\)/,
  "A non-host member must transition from InParty through MatchFound when assignment arrives");
assert.match(lobbyManager, /ApplySynchronizedMatchPhase/,
  "The lobby model must apply the party-visible matchmaking phase");
assert.match(lobbyManager, /SetReturnedFromMatch\(onlineMember\.HasReturnedFromMatch\)/,
  "Lobby model must import each member's return state");
assert.match(lobbyHud, /RETURNED[\s\S]*MATCH\/NOT RETURNED/,
  "Lobby HUD must distinguish returned members from members still away from the lobby");

const partyRecoveryBridge = readFileSync("Assets/Scripts/RECON/RECONMultiplayerServicesBridge.cs", "utf8");
const partyRecoveryHud = readFileSync("Assets/Scripts/RECON/RECONLobbyHUD.cs", "utf8");
assert.match(partyRecoveryBridge, /GetJoinedSessionIdsAsync\(\)/,
  "Party recovery must inspect the authenticated player's existing session memberships");
assert.match(partyRecoveryBridge, /ReconnectToSessionAsync\([\s\S]*ReconnectSessionOptions\s*\{\s*Type\s*=\s*savedSessionType\s*\}/,
  "Party recovery must use the saved session type with the SDK reconnect API");
assert.match(partyRecoveryBridge, /PartySessionPreferencePrefix[\s\S]*PlayerPrefs\.SetString[\s\S]*session\.Id/,
  "Party session ID and type must be persisted locally for app-restart recovery");
assert.match(partyRecoveryBridge, /SavePartySessionIdentity\(currentSession\)/,
  "Newly created and joined party sessions must be persisted immediately");
assert.match(partyRecoveryBridge, /if \(!isStillMember\)[\s\S]*ClearSavedPartySessionIdentity\(\)/,
  "Recovery must clear stale membership references rather than silently creating or rejoining parties");
assert.match(partyRecoveryBridge, /if \(HasSavedPartySession\)[\s\S]*previous party membership is saved/,
  "Creating or joining another party must be blocked while a previous membership is unresolved");
assert.match(partyRecoveryBridge, /currentSession\.ReconnectAsync\(\)/,
  "An active party session must support reconnecting after a momentary network interruption");
assert.match(partyRecoveryBridge, /OnApplicationFocus\(bool hasFocus\)[\s\S]*TryStartAutomaticCurrentSessionReconnect/,
  "Returning to the app must trigger a throttled party reconnection attempt");
assert.match(partyRecoveryBridge, /NetworkReachability\.NotReachable[\s\S]*TryStartAutomaticCurrentSessionReconnect/,
  "Restoring network reachability must trigger party reconnection");
assert.match(partyRecoveryBridge, /TryReconnectPartyAsync\(\)/,
  "Lobby retry control must select active-session or saved-session recovery");
assert.match(partyRecoveryBridge, /TryReconnectToSavedPartyAsync\(\)/,
  "Bridge must expose an explicit retry path for saved party recovery");
assert.match(partyRecoveryHud, /RECONNECT SAVED PARTY[\s\S]*OnReconnectParty/,
  "Lobby HUD must expose manual retry for a saved party session");
assert.match(partyRecoveryBridge, /ClearSavedPartySessionIdentity\(\)/,
  "Explicit leave and service removal must clear the local saved party reference");

const matchRuntime = readFileSync("Assets/RECON/Entities/RECONPlayerComponents.cs", "utf8");
const safeZoneSystem = readFileSync("Assets/RECON/Entities/RECONServerSafeZoneSystem.cs", "utf8");
const clientHudSnapshot = readFileSync("Assets/RECON/Entities/RECONClientHudSnapshotSystem.cs", "utf8");
const gameplayHud = readFileSync("Assets/Scripts/RECON/RECONGameplayHUD.cs", "utf8");
assert.match(matchRuntime, /GhostField\] public int SafeZoneTotalPhases/,
  "Safe-zone phase count must replicate with the authoritative match runtime");
assert.match(safeZoneSystem, /SafeZoneTotalPhases = math\.max\(1, config\.TotalPhases\)/,
  "Dedicated server must publish the configured total number of zone phases");
assert.match(safeZoneSystem, /SafeZoneTargetRadius = GetTargetRadius\(config, runtime\.SafeZonePhase\)/,
  "Dedicated server must publish the next safe-zone target during inter-phase waits");
for (const field of ["ConnectedPlayers", "ExpectedPlayers", "RosterReady", "ParticipantsAtStart", "SafeZoneTotalPhases", "SafeZoneTargetRadius"]) {
  assert.ok(clientHudSnapshot.includes(field),
    `Client HUD snapshot is missing replicated match lifecycle field: ${field}`);
}
assert.match(gameplayHud, /ecsSnapshot\.ConnectedPlayers[\s\S]*ecsSnapshot\.ExpectedPlayers[\s\S]*WAITING FOR SQUAD/,
  "HUD must distinguish an incomplete admitted roster from an active warmup");
assert.match(gameplayHud, /WARMUP[\s\S]*WarmupRemaining/,
  "HUD warmup countdown must use the replicated server timer");
assert.match(gameplayHud, /SafeZoneTotalPhases[\s\S]*FINAL ZONE/,
  "HUD must show an explicit final-zone state after the last shrink phase");
assert.match(gameplayHud, /SHRINKING[\s\S]*SafeZoneTargetRadius/,
  "HUD must show the server-replicated shrink timer and target radius");
assert.match(gameplayHud, /NEXT SHRINK[\s\S]*SafeZoneWaitRemaining[\s\S]*SafeZoneTargetRadius/,
  "HUD must show the inter-phase countdown and upcoming target radius");
assert.match(gameplayHud, /if \(hasEcsSnapshot\)[\s\S]*ALIVE  " \+ Mathf\.Max\(0, ecsSnapshot\.AlivePlayers\)/,
  "The replicated alive-player count must not be overwritten by the legacy prototype fallback");
assert.doesNotMatch(gameplayHud, /;\\n\s*(?:if|ammoText\.text)/,
  "Gameplay HUD source must not contain escaped newline tokens outside C# string literals");

const admissionBootstrap = readFileSync(
  "Assets/RECON/Entities/RECONServerAdmissionBootstrapSystem.cs", "utf8");
const rosterParser = readFileSync(
  "Assets/RECON/Entities/RECONMatchmakerRosterParser.cs", "utf8");
assert.match(rosterParser, /MaximumMatchPlayers = 100/,
  "The trusted Matchmaker roster parser must enforce the hard 100-player ceiling");
assert.match(admissionBootstrap, /RECONPlayerSpawner[\s\S]*PlayerPrefab[\s\S]*RECONMatchConfig/,
  "Dedicated-server startup must load capacity limits from the baked player Ghost");
assert.match(admissionBootstrap, /matchConfig\.MaximumPlayers[\s\S]*MaximumMatchPlayers/,
  "Dedicated-server startup must reject baked capacity above the hard 100-player ceiling");
assert.match(admissionBootstrap, /entries\.Length < matchConfig\.MinimumPlayers/,
  "Dedicated-server startup must reject rosters too small to start a Battle Royale");
assert.match(admissionBootstrap, /entries\.Length > matchConfig\.MaximumPlayers/,
  "Dedicated-server startup must reject rosters larger than the baked match capacity");
assert.match(admissionBootstrap, /Server player Ghost or its baked RECONMatchConfig is missing/,
  "Dedicated-server startup must fail closed when authoritative capacity configuration is missing");

const matchLifecycle = readFileSync(
  "Assets/RECON/Entities/RECONServerBattleRoyaleMatchSystem.cs", "utf8");
assert.match(matchLifecycle, /registered > config\.MaximumPlayers \|\| expectedPlayers > config\.MaximumPlayers/,
  "Server match lifecycle must fail closed if connected Ghosts or admitted roster exceed capacity");
assert.match(matchLifecycle, /runtime\.State = Completed;[\s\S]*runtime\.WinnerNetworkId = 0;[\s\S]*invalidRosterStatus\.State = 3/,
  "An over-capacity server population must abort without declaring a winner");
assert.match(matchLifecycle, /for \(int i = 0; i < entities\.Length; i\+\+\)\s*runtimeLookup\[entities\[i\]\] = runtime;[\s\S]*return;/,
  "The aborted match state must be replicated to connected player Ghosts before the system exits");


const playerCash = readFileSync("Assets/RECON/Entities/RECONPlayerComponents.cs", "utf8");
const cashPickupAuthoring = readFileSync("Assets/RECON/Entities/RECONLootItemAuthoring.cs", "utf8");
const cashPickupSystem = readFileSync("Assets/RECON/Entities/RECONServerLootPickupSystem.cs", "utf8");
const cashHudSnapshot = readFileSync("Assets/RECON/Entities/RECONClientHudSnapshotSystem.cs", "utf8");
const cashHud = readFileSync("Assets/Scripts/RECON/RECONGameplayHUD.cs", "utf8");
assert.match(playerCash, /GhostField\] public int MatchCash/,
  "Match Cash must be a replicated player wallet field");
assert.match(cashPickupAuthoring, /MatchCash = 14/,
  "Cash must have a dedicated in-match pickup type");
assert.match(cashPickupSystem, /case 14:[\s\S]*playerVitals\.MatchCash[\s\S]*DestroyEntity\(nearest\)/,
  "Only the dedicated server pickup path may credit and consume match cash pickups");
assert.match(cashHudSnapshot, /MatchCash = health\.MatchCash/,
  "The HUD must read the server-replicated match wallet");
assert.match(cashHud, /MATCH CASH[\s\S]*ecsSnapshot\.MatchCash/,
  "The gameplay HUD must display match-only cash separately from lobby currency");


const recommissionArena = readFileSync("Assets/RECON/Entities/RECONRecommissionArenaAuthoring.cs", "utf8");
assert.match(recommissionArena, /RECONRecommissionArenaConfig/,
  "Recommission must have a baked dedicated arena configuration");
assert.match(recommissionArena, /PlayerOneSpawn[\s\S]*PlayerTwoSpawn[\s\S]*DuelTimeLimitSeconds/,
  "Recommission arena must define two duel spawn points and a duel time limit");
assert.match(recommissionArena, /ReturnAboveAircraftMeters[\s\S]*ReturnAboveEliminationMeters/,
  "Recommission victory redeployment must be configured above aircraft altitude and the prior elimination position");
assert.match(recommissionArena, /spawnOne, spawnTwo[\s\S]*minimumSeparation/,
  "Recommission arena baking must reject overlapping duel spawn points");


const aircraftAuthoring = readFileSync("Assets/RECON/Entities/RECONAircraftDeploymentAuthoring.cs", "utf8");
const aircraftSystem = readFileSync("Assets/RECON/Entities/RECONServerAircraftDeploymentSystem.cs", "utf8");
const aircraftMatch = readFileSync("Assets/RECON/Entities/RECONServerBattleRoyaleMatchSystem.cs", "utf8");
const aircraftHudSnapshot = readFileSync("Assets/RECON/Entities/RECONClientHudSnapshotSystem.cs", "utf8");
const aircraftHud = readFileSync("Assets/Scripts/RECON/RECONGameplayHUD.cs", "utf8");
const aircraftInput = readFileSync("Assets/RECON/Entities/RECONPlayerMovementSystems.cs", "utf8");
const aircraftCharacterInput = readFileSync("Assets/RECON/Entities/RECONCharacterControllerInputSystem.cs", "utf8");
const aircraftMobileInput = readFileSync("Assets/Scripts/RECON/MobileInput.cs", "utf8");
const aircraftSpawner = readFileSync("Assets/RECON/Entities/RECONPlayerSpawnerAuthoring.cs", "utf8");
const aircraftEliminationFlow = readFileSync("Assets/RECON/Entities/RECONServerEliminationFlowSystem.cs", "utf8");
assert.match(aircraftAuthoring, /LandingCenter[\s\S]*LandingRadius[\s\S]*ParachuteOpenHeight/,
  "Aircraft authoring must bake the landing boundary and parachute opening height");
assert.match(aircraftCharacterInput, /insideLandingBoundary[\s\S]*LandingRadius[\s\S]*control\.ValueRW\.MoveVector = math\.normalizesafe\(landingOffset\)/,
  "KCC touchdown must be rejected outside the playable landing circle and guided inward");
assert.match(aircraftEliminationFlow, /flow\.FlowState == EliminatedAwaitingSponsor \|\|[\s\S]*flow\.FlowState == AwaitingSoloAircraft/,
  "An alive Recommission winner must retain ReturnSkyfall until the aircraft system consumes it");
assert.match(aircraftSystem, /soloRedeploymentEligible[\s\S]*flow\.FlowState == 2[\s\S]*vitals\.IsEliminated[\s\S]*flow\.FlowState = 0/,
  "Only eliminated Solo players awaiting their first redeployment may board a later aircraft");
assert.match(aircraftSystem, /runtime\.State == 2 && flow\.FlowState == 5[\s\S]*ReturnAboveAircraftMeters[\s\S]*ReturnAboveEliminationMeters[\s\S]*vitals\.IsEliminated = false/,
  "Recommission winners must immediately skyfall above both required altitude references");
assert.match(aircraftHud, /SOLO REDEPLOYMENT[\s\S]*NEXT AIRCRAFT/,
  "The HUD must tell Solo players when their free aircraft redeployment is pending");
assert.match(aircraftAuthoring, /RouteStart[\s\S]*RouteEnd[\s\S]*RedeploymentIntervalSeconds/,
  "Aircraft authoring must bake a route and recurring pass interval");
assert.match(aircraftSystem, /WorldSystemFilterFlags\.ServerSimulation[\s\S]*TryGetSingleton<RECONAircraftDeploymentConfig>/,
  "Aircraft schedule must be driven only by the server from baked configuration");
assert.match(aircraftSystem, /runtime\.RosterReady[\s\S]*BeginPass[\s\S]*InitialPass/,
  "Initial aircraft pass must wait for the trusted roster");
assert.match(aircraftSystem, /RedeploymentIntervalSeconds[\s\S]*FinalRedeploymentCutoffSeconds/,
  "Repeat aircraft passes must respect the configured interval and final cutoff");
assert.match(aircraftMatch, /runtime\.AircraftPhase == 2/,
  "Match warmup must not begin until the initial aircraft pass completes");
assert.match(aircraftHudSnapshot, /AircraftPassSequence = matchState\.AircraftPassSequence[\s\S]*NextAircraftRemaining = matchState\.NextAircraftRemaining/,
  "Aircraft phase and countdown must reach the local HUD snapshot");
assert.match(aircraftSpawner, /new RECONAircraftPlayerState\(\)/,
  "Player Ghost prefab must include replicated aircraft boarding state");
assert.match(aircraftSystem, /AircraftJump\.IsSet[\s\S]*deployment\.State = 2[\s\S]*VerticalVelocity = -12f/,
  "The server must accept a jump event only during a valid aircraft pass");
assert.match(aircraftInput, /deploymentState\.State == 2[\s\S]*deploymentState\.State == 3[\s\S]*VerticalVelocity = -8\.5f/,
  "Predicted movement must simulate freefall and parachute descent");
assert.match(aircraftCharacterInput, /aircraft\.State == 1[\s\S]*aircraft\.State == 2[\s\S]*aircraft\.State == 3[\s\S]*AirMaxSpeed = aircraft\.State == 2 \? 7f : 16f/,
  "Kinematic Character Controller players must receive boarding, freefall, and parachute movement settings");
assert.match(aircraftCharacterInput, /aircraft\.State == 3[\s\S]*movementSettings\.Gravity[\s\S]*float3\.zero[\s\S]*body\.RelativeVelocity\.y = -8\.5f/,
  "Parachute movement must hold a bounded terminal descent speed");
assert.match(aircraftMobileInput, /PressAircraftJump\(\)[\s\S]*AircraftJumpPressed/,
  "Mobile UI must send an aircraft jump input event");
assert.match(aircraftHud, /JUMP FROM AIRCRAFT[\s\S]*PARACHUTE OPEN[\s\S]*STEER TO LAND/,
  "The gameplay HUD must display initial and recurring aircraft status");

const eliminationFlow = readFileSync("Assets/RECON/Entities/RECONServerEliminationFlowSystem.cs", "utf8");
const playerSpawner = readFileSync("Assets/RECON/Entities/RECONPlayerSpawnerAuthoring.cs", "utf8");
assert.match(playerSpawner, /AddComponent\(prefabEntity, new RECONPlayerRedeploymentState\(\)\)/,
  "Every player Ghost prefab must bake the replicated redeployment state");
assert.match(eliminationFlow, /WorldSystemFilterFlags\.ServerSimulation/,
  "Elimination and squad wipe decisions must run only on the dedicated server");
assert.match(eliminationFlow, /EliminationCount == 1[\s\S]*AwaitingSoloAircraft[\s\S]*EliminationCount == 2[\s\S]*RecommissionQueued[\s\S]*ReturnToLobby/,
  "Solo progression must be aircraft, Recommission, then lobby on another elimination");
assert.match(eliminationFlow, /squadSize <= 1[\s\S]*continue;[\s\S]*anyAlive[\s\S]*FlowState = ReturnToLobby/,
  "Squad wipe return must apply to multi-player squads, not Solo players");
assert.match(eliminationFlow, /RecommissionResult == 1[\s\S]*ReturnSkyfall[\s\S]*RecommissionResult == 2[\s\S]*ReturnToLobby/,
  "Recommission wins and losses must produce distinct authoritative outcomes");


const recommissionDuel = readFileSync("Assets/RECON/Entities/RECONServerRecommissionDuelSystem.cs", "utf8");
const lobbyReturnController = readFileSync("Assets/Scripts/RECON/RECONEliminationReturnController.cs", "utf8");
assert.match(recommissionDuel, /WorldSystemFilterFlags\.ServerSimulation/,
  "Recommission pairing and duel resolution must be server authoritative");
assert.match(recommissionDuel, /squadLookup\[candidate\]\.SquadId == squadLookup\[first\]\.SquadId/,
  "Recommission must never pair players from the same squad");
assert.match(recommissionDuel, /arena\.PlayerOneSpawn/,
  "Recommission pairing must use the first baked arena spawn");
assert.match(recommissionDuel, /arena\.PlayerTwoSpawn/,
  "Recommission pairing must use the second baked arena spawn");
assert.match(recommissionDuel, /firstFlow\.FlowState = RecommissionActive[\s\S]*secondFlow\.FlowState = RecommissionActive/,
  "Recommission pairing must activate both duelists");
assert.match(recommissionDuel, /DuelTimeRemaining[\s\S]*ReturnToLobby[\s\S]*ReturnSkyfall/,
  "Recommission must resolve knockout, ring-out and timeout outcomes");
assert.match(lobbyReturnController, /ComponentType\.ReadOnly<GhostOwnerIsLocal>/,
  "The elimination return controller must monitor only the local owned Ghost");
assert.match(lobbyReturnController, /FlowState != 6/,
  "The elimination return controller must wait for the server ReturnToLobby state");
assert.match(lobbyReturnController, /ReturnToPartyFromReconnect\(\)/,
  "The elimination return controller must invoke the persistent party-return flow");


const teammateRedeploy = readFileSync(
  "Assets/RECON/Entities/RECONServerTeammateRedeploymentSystem.cs", "utf8");
const teammateInput = readFileSync("Assets/RECON/Entities/RECONPlayerMovementSystems.cs", "utf8");
const teammateMobileInput = readFileSync("Assets/Scripts/RECON/MobileInput.cs", "utf8");
const teammateHud = readFileSync("Assets/Scripts/RECON/RECONGameplayHUD.cs", "utf8");
const teammateSnapshot = readFileSync("Assets/RECON/Entities/RECONClientHudSnapshotSystem.cs", "utf8");
assert.match(teammateRedeploy, /WorldSystemFilterFlags\.ServerSimulation/,
  "Teammate redeployment purchases must execute only on the dedicated server");
assert.match(teammateRedeploy, /const int RedeploymentCost = 4000/,
  "Teammate redeployment must cost exactly 4,000 match Cash");
assert.match(teammateRedeploy, /sponsorMatch\.State != 2[\s\S]*squadId <= 0[\s\S]*sponsorVitals\.MatchCash < RedeploymentCost/,
  "Only an active, living teammate with sufficient match Cash may sponsor");
assert.match(teammateRedeploy, /squadLookup\[candidate\]\.SquadId != squadId/,
  "Sponsor and eliminated target must share the server-assigned squad ID");
assert.match(teammateRedeploy, /targetFlow\.FlowState != 1[\s\S]*targetFlow\.HasUsedSponsorRedeployment/,
  "Only an eliminated teammate who has not used a sponsored redeployment may be selected");
assert.match(teammateRedeploy, /sponsorVitals\.MatchCash -= RedeploymentCost[\s\S]*restoredFlow\.HasUsedSponsorRedeployment = true/,
  "The server must debit the sponsor and consume the target's one-time entitlement in one simulation transition");
assert.match(teammateRedeploy, /sponsorPosition\.y \+ 25f[\s\S]*restoredAircraft\.State = 2[\s\S]*restoredMovement\.VerticalVelocity = -12f/,
  "A paid teammate redeployment must immediately start a skyfall above the living sponsor");
assert.match(teammateInput, /SponsorRedeployTargetNetworkId[\s\S]*SponsorRedeploy\.Set\(\)/,
  "The teammate target selector and purchase request must travel through Netcode input");
assert.match(teammateMobileInput, /SelectSponsorRedeployTarget[\s\S]*PressSponsorRedeploy/,
  "Mobile UI must expose teammate selection and the sponsor request action");
assert.match(teammateHud, /REDEPLOY TEAMMATE · 4,000[\s\S]*SelectTeammateForRedeployment/,
  "Gameplay HUD must expose the fixed-cost teammate redeployment action and roster integration hook");
assert.match(teammateSnapshot, /HasUsedSponsorRedeployment = redeployment\.ValueRO\.HasUsedSponsorRedeployment/,
  "The HUD must use the server-replicated one-use sponsorship state");

const resultAuthoring = readFileSync("Assets/RECON/Entities/RECONMatchAdmissionAuthoring.cs", "utf8");
const resultLifecycle = readFileSync("Assets/RECON/Entities/RECONServerBattleRoyaleMatchSystem.cs", "utf8");
assert.ok(resultAuthoring.includes("RECONMatchResultSummary") &&
  resultAuthoring.includes("RECONMatchParticipantResult") &&
  resultAuthoring.includes("WinnerUnityPlayerId"),
  "The server admission singleton must bake persistent match-result identity storage");
assert.ok(resultLifecycle.includes("CapturePersistentParticipantResults") &&
  resultLifecycle.includes("DynamicBuffer<RECONMatchAdmissionEntry> roster") &&
  resultLifecycle.includes("entry.UnityPlayerId") &&
  resultLifecycle.includes("entry.RecoverySnapshot.CombatStats") &&
  resultLifecycle.includes("summary.WinnerUnityPlayerId = winnerPlayerId"),
  "Completed matches must capture stable player IDs, squad IDs and server-side statistics including disconnected snapshots");
assert.ok(resultLifecycle.includes("summary.Captured ||") &&
  resultLifecycle.includes("Placement = 0"),
  "Result capture must be idempotent and must not invent an unimplemented placement rank");


const resultPublisher = readFileSync("Assets/RECON/Entities/RECONServerRecoveryHeartbeatSystem.cs", "utf8");
assert.match(resultPublisher, /ReportParticipantResultsAsync[\s\S]*\/v1\/matches\/[\s\S]*\/participants\?environmentId=/,
  "Dedicated server must publish its participant batch to the coordinator");
assert.match(resultPublisher, /await RECONMatchRecoveryServiceClient\.ReportParticipantResultsAsync[\s\S]*await RECONMatchRecoveryServiceClient\.ReportMatchCompletionAsync/,
  "Participant results must be durably accepted before match completion closes the match");
assert.match(resultPublisher, /participantBuffer\.Length != runtime\.ParticipantsAtStart/,
  "The server must refuse to close a started match before the complete trusted participant roster is captured");
assert.match(resultPublisher, /RECON_SERVER_GENERATION must be explicitly configured/,
  "Match completion reporting must fail closed when server generation is missing");
assert.doesNotMatch(resultPublisher, /if \(string\.IsNullOrWhiteSpace\(generationText\)\)\s*generationText = "1"/,
  "Server result reporting must not silently assume generation one");
const approvalGeneration = readFileSync("Assets/RECON/Entities/RECONConnectionApprovalSystems.cs", "utf8");
assert.doesNotMatch(approvalGeneration, /if \(string\.IsNullOrWhiteSpace\(generationText\)\)\s*generationText = "1"/,
  "Admission verification must fail closed instead of defaulting to generation one");

const historyModuleSource = readFileSync("CloudCode/RECONMatchmaking/RECONAdmissionCredentialModule.cs", "utf8");
assert.match(historyModuleSource, /CloudCodeFunction\("GetMyMatchHistory"\)/,
  "Authenticated player match history must be exposed through Cloud Code");
assert.match(historyModuleSource, /GetMyMatchHistory\([\s\S]*IExecutionContext context[\s\S]*IGameApiClient gameApiClient/,
  "History identity must come from the authenticated execution context");
assert.match(historyModuleSource, /Uri\.EscapeDataString\(context\.PlayerId\)[\s\S]*environmentId=/,
  "History must be scoped to the authenticated player and environment");
assert.match(historyModuleSource, /RECON_RECOVERY_LOOKUP_API_TOKEN[\s\S]*RECON_CHECKPOINT_API_URL[\s\S]*Bearer/,
  "The read-only lookup token must come from Secret Manager and be used server-to-server");
const historyFunction = historyModuleSource.slice(historyModuleSource.indexOf('[CloudCodeFunction("GetMyMatchHistory")'), historyModuleSource.indexOf("private static bool IsSafePlayerId"));
assert.doesNotMatch(historyFunction, /string playerId|playerId\s*,/,
  "History function must not accept a caller-selected player ID");
const leaderboardModuleSource = readFileSync("CloudCode/RECONMatchmaking/RECONAdmissionCredentialModule.cs", "utf8");
assert.match(leaderboardModuleSource, /CloudCodeFunction\("GetSeasonLeaderboard"\)/,
  "Seasonal leaderboard must be exposed through Cloud Code");
assert.match(leaderboardModuleSource, /GetSeasonLeaderboard\([\s\S]*IExecutionContext context[\s\S]*IGameApiClient gameApiClient[\s\S]*string category[\s\S]*string season/,
  "Leaderboard environment and caller must come from authenticated execution context");
assert.match(leaderboardModuleSource, /RECON_RECOVERY_LOOKUP_API_TOKEN[\s\S]*RECON_CHECKPOINT_API_URL[\s\S]*\/v1\/leaderboards\//,
  "Cloud Code must proxy leaderboard reads using the private lookup token");
const leaderboardClient = readFileSync("Assets/Scripts/RECON/RECONLeaderboardClient.cs", "utf8");
assert.match(leaderboardClient, /endpointName = "GetSeasonLeaderboard"/,
  "Unity leaderboard client must call the authenticated Cloud Code endpoint");
assert.match(leaderboardClient, /category != "solo"[\s\S]*category != "duo"[\s\S]*category != "squad"/,
  "Unity client must restrict categories to Solo, Duo and Squad");
const leaderboardHud = readFileSync("Assets/Scripts/RECON/RECONLeaderboardHUD.cs", "utf8");
assert.match(leaderboardHud, /SOLO[\s\S]*DUO[\s\S]*SQUAD[\s\S]*LoadAsync/,
  "Leaderboard UI must support all three categories and load selected standings");
assert.match(leaderboardHud, /entry\.displayName[\s\S]*entry\.playerId\.Substring\(0,12\)/,
  "Leaderboard UI must prefer the trusted profile callsign and retain a bounded ID fallback");
const lobbyLeaderboard = readFileSync("Assets/Scripts/RECON/RECONLobbyHUD.cs", "utf8");
assert.match(lobbyLeaderboard, /SEASON LEADERBOARDS[\s\S]*OnOpenLeaderboards[\s\S]*leaderboardHUD\.Toggle/,
  "Lobby must expose the seasonal leaderboard screen");
const historyClient = readFileSync("Assets/Scripts/RECON/RECONMatchHistoryClient.cs", "utf8");
assert.match(historyClient, /CallModuleEndpointAsync<RECONPlayerMatchHistoryResponse>[\s\S]*moduleName, endpointName, args/,
  "The Unity client must call the authenticated Cloud Code history module");
assert.match(historyClient, /No player ID is sent[\s\S]*AuthenticationService\.Instance\.PlayerId/,
  "The client must not choose a player ID for history queries");
assert.match(historyClient, /response\.playerId, authenticatedPlayerId/,
  "The client must reject history belonging to another authenticated player");
const profileHud = readFileSync("Assets/Scripts/RECON/RECONPlayerProfileHUD.cs", "utf8");
assert.match(profileHud, /MATCHES[\s\S]*WINS[\s\S]*WIN RATE[\s\S]*TOTAL KILLS/,
  "Player profile must summarize completed match performance");
assert.match(profileHud, /LoadMyHistoryAsync\(\)/,
  "Player profile must load through the authenticated history client");
assert.match(profileHud, /PLACE NOT YET CALCULATED/,
  "Uncalculated placement must not be presented as a real rank");
assert.match(profileHud, /ScrollRect[\s\S]*content/,
  "Match history must use a scrollable list");
const rankingSystem = readFileSync("Assets/RECON/Entities/RECONServerBattleRoyaleMatchSystem.cs", "utf8");
const rankingComponents = readFileSync("Assets/RECON/Entities/RECONPlayerComponents.cs", "utf8");
assert.match(rankingComponents, /MatchEliminationOrder[\s\S]*TotalEliminations/,
  "Match-wide elimination ordering must be stored in authoritative state");
assert.match(rankingSystem, /recordedEliminationThisTick[\s\S]*MatchEliminationOrder/,
  "Server must stamp newly eliminated players with match-wide order");
assert.match(rankingSystem, /AssignAuthoritativePlacements[\s\S]*CompareRankingRows/,
  "Server must calculate deterministic placements before publishing participant results");
assert.match(rankingSystem, /RankingGroupKey[\s\S]*SquadId/,
  "Team modes must share placement across squad members");
assert.match(readFileSync("Backend/RECONRecoveryCoordinator/Program.cs", "utf8"),
  /p\.placement < 1[\s\S]*rankingGroups[\s\S]*contiguous server-ranked order/,
  "Coordinator must reject missing, duplicated or non-contiguous squad placements");
const lobbyHudProfileSource = readFileSync("Assets/Scripts/RECON/RECONLobbyHUD.cs", "utf8");
assert.match(lobbyHudProfileSource, /PLAYER PROFILE \/ MEDALS \/ ARMORY[\s\S]*OnOpenPlayerProfile/,
  "Lobby must expose the player profile entry point");
console.log("RECON Cloud Code, party recovery, capacity, match-cash, Recommission, aircraft, teammate redeployment, durable result publication, authenticated history client, and profile HUD checks passed.");

const accountProfileModule = readFileSync("CloudCode/RECONMatchmaking/RECONPlayerProfileModule.cs", "utf8");
assert.match(accountProfileModule, /CloudCodeFunction\("GetMyPlayerProfile"\)/,
  "Account profile reads must be exposed through authenticated Cloud Code");
assert.match(accountProfileModule, /CloudCodeFunction\("CheckMyCallsignAvailability"\)/,
  "Callsign availability must be exposed through authenticated Cloud Code");
assert.match(accountProfileModule, /CloudCodeFunction\("ClaimMyCallsign"\)/,
  "Callsign claims must be exposed through authenticated Cloud Code");
assert.match(accountProfileModule, /context\.PlayerId[\s\S]*RECON_RECOVERY_LOOKUP_API_TOKEN[\s\S]*Bearer/,
  "Profile identity must come from the authenticated caller and private service token");
assert.match(accountProfileModule, /NormalizeUsername[\s\S]*char\.IsAsciiLetterOrDigit/,
  "Cloud Code must validate callsigns before proxying them");
const accountClient = readFileSync("Assets/Scripts/RECON/RECONAccountProfileClient.cs", "utf8");
assert.match(accountClient, /GetMyPlayerProfile[\s\S]*CheckMyCallsignAvailability[\s\S]*ClaimMyCallsign/,
  "Unity must expose authenticated profile, availability and claim calls");
const accountHud = readFileSync("Assets/Scripts/RECON/RECONAccountIdentityHUD.cs", "utf8");
assert.ok(accountHud.includes("CALLSIGN: NOT CLAIMED") &&
  accountHud.includes('"CHECK"') && accountHud.includes('"CLAIM CALLSIGN"'),
  "Lobby account UI must support checking and claiming a permanent callsign");
const lobbyAccount = readFileSync("Assets/Scripts/RECON/RECONLobbyHUD.cs", "utf8");
assert.match(lobbyAccount, /ACCOUNT \/ CALLSIGN[\s\S]*OnOpenAccountIdentity[\s\S]*accountIdentityHUD\.Toggle/,
  "Lobby must expose the account identity screen");

const cosmeticVisualRegistry = readFileSync("Assets/Scripts/RECON/RECONCosmeticVisualRegistry.cs", "utf8");
const cosmeticSelectionSource = readFileSync("Assets/Scripts/RECON/CharacterSelectionManager.cs", "utf8");
const cosmeticGhostSource = readFileSync("Assets/RECON/Entities/RECONPlayerComponents.cs", "utf8");
assert.match(cosmeticVisualRegistry, /ApplyEquipped/);
assert.match(cosmeticSelectionSource, /RefreshPreviewCosmetics/);
assert.match(cosmeticGhostSource, /RECONPlayerCosmeticState[\s\S]*OperatorSkinId[\s\S]*WeaponSkinId[\s\S]*ParachuteId/);


const cosmeticGhostRegistry = readFileSync(
  "Assets/Scripts/RECON/RECONCosmeticGhostPresentationRegistry.cs", "utf8");
const cosmeticGhostPresentation = readFileSync(
  "Assets/RECON/Entities/RECONCosmeticGhostPresentationSystem.cs", "utf8");
assert.match(cosmeticGhostPresentation, /WorldSystemFilterFlags\.ClientSimulation[\s\S]*PresentationSystemGroup/,
  "Cosmetic visual proxies must run only in the client presentation world");
assert.match(cosmeticGhostPresentation, /ComponentType\.ReadOnly<RECONPlayerCosmeticState>/,
  "The presentation bridge must consume replicated player cosmetic state");
assert.match(cosmeticGhostPresentation, /ComponentType\.ReadOnly<GhostOwner>/,
  "Only player Ghosts with network ownership identity may receive visual proxies");
assert.match(cosmeticGhostPresentation, /registry\.Synchronize\(entity,\s*cosmetics\.OperatorSkinId/,
  "Every client-visible player Ghost must receive its replicated operator skin");
assert.match(cosmeticGhostRegistry, /Resolve[\s\S]*defaultOperatorPrefab/,
  "Missing or unknown cosmetic IDs must fall back to the default operator visual");
assert.match(cosmeticGhostRegistry, /RemoveMissing[\s\S]*ClearAll/,
  "Destroyed or despawned Ghosts must not leave orphaned visual proxies");
assert.match(cosmeticGhostRegistry, /presentation only[\s\S]*no gameplay colliders/,
  "Cosmetic prefabs must remain visual-only and cannot add gameplay authority");

const cosmeticPresentationRegistry = readFileSync(
  "Assets/Scripts/RECON/RECONCosmeticGhostPresentationRegistry.cs", "utf8");
const cosmeticPresentationSystem = readFileSync(
  "Assets/RECON/Entities/RECONCosmeticGhostPresentationSystem.cs", "utf8");
assert.match(cosmeticPresentationSystem, /HasComponent<RECONPlayerMovementState>[\s\S]*HasComponent<RECONWeaponInventory>[\s\S]*HasComponent<RECONAircraftPlayerState>/,
  "Presentation bridge must safely read optional movement, weapon and aircraft states");
assert.match(cosmeticPresentationSystem, /SelectedWeaponType[\s\S]*cosmetics\.WeaponSkinId[\s\S]*cosmetics\.ParachuteId/,
  "Equipped weapon and parachute cosmetics must be routed from replicated Ghost state");
assert.match(cosmeticPresentationRegistry, /SyncAnimator[\s\S]*SetFloat[\s\S]*SetBool[\s\S]*SetInteger/,
  "Operator animation parameters must be driven from replicated movement and weapon state");
assert.match(cosmeticPresentationRegistry, /weaponSocketPath[\s\S]*defaultWeaponPrefab[\s\S]*SyncWeapon/,
  "Selected weapon visual must attach to the configured hand socket");
assert.match(cosmeticPresentationRegistry, /parachuteSocketPath[\s\S]*defaultParachutePrefab[\s\S]*SyncParachute/,
  "Parachute visual must attach only while the replicated parachute state is active");
assert.match(cosmeticPresentationRegistry, /FindSocket[\s\S]*Animator\.StringToHash/,
  "Animator parameter hashes and explicit rig attachment sockets must be configurable");


const combatVisualRegistry = readFileSync(
  "Assets/Scripts/RECON/RECONCombatVisualPresentationRegistry.cs", "utf8");
const combatVisualSystem = readFileSync(
  "Assets/RECON/Entities/RECONCombatVisualPresentationSystem.cs", "utf8");
const cosmeticGhostRegistrySource = readFileSync(
  "Assets/Scripts/RECON/RECONCosmeticGhostPresentationRegistry.cs", "utf8");
const weaponComponents = readFileSync(
  "Assets/RECON/Entities/RECONPlayerComponents.cs", "utf8");
const serverWeaponSystem = readFileSync(
  "Assets/RECON/Entities/RECONServerWeaponSystem.cs", "utf8");
assert.ok(
  weaponComponents.includes("ShotSequence") && weaponComponents.includes("ImpactSequence") &&
  weaponComponents.includes("ImpactKind") && weaponComponents.includes("ImpactX") &&
  weaponComponents.includes("ImpactY") && weaponComponents.includes("ImpactZ"),
  "Combat presentation must consume the replicated authoritative shot and impact event fields");
assert.ok(serverWeaponSystem.includes("weaponState.ShotSequence++"),
  "Only a server-confirmed shot may increment the replicated shot sequence");
assert.ok(serverWeaponSystem.includes("weaponState.ImpactSequence++"),
  "Only a server ray hit may increment the replicated impact sequence");
assert.ok(combatVisualSystem.includes("WorldSystemFilterFlags.ClientSimulation") &&
  combatVisualSystem.includes("PresentationSystemGroup"),
  "Combat effects must run only in client presentation");
assert.ok(combatVisualSystem.includes("GhostOwnerIsLocal"),
  "First-person weapon presentation must be restricted to the locally owned Ghost");
assert.ok(combatVisualSystem.includes("ShotSequence") &&
  combatVisualSystem.includes("ImpactSequence") &&
  combatVisualSystem.includes("DamageFeedbackSequence"),
  "Shot, impact and damage visuals must be driven by replicated event counters");
assert.ok(combatVisualRegistry.includes("ProcessShot") &&
  combatVisualRegistry.includes("SpawnAttached") &&
  combatVisualRegistry.includes("muzzleFlashPrefab"),
  "Confirmed shots must trigger optional muzzle-flash and shell-ejection effects");
assert.ok(combatVisualRegistry.includes("ProcessImpact") &&
  combatVisualRegistry.includes("impactKind==1?fleshImpactPrefab:worldImpactPrefab") &&
  combatVisualSystem.includes("registry.ProcessImpact(weapon.ImpactKind") &&
  combatVisualSystem.includes("weapon.ImpactX,weapon.ImpactY,weapon.ImpactZ"),
  "Impact effects must use the server-reported impact location and kind");
assert.ok(combatVisualRegistry.includes("ProcessDamage") &&
  combatVisualRegistry.includes("hitReactionTrigger"),
  "Damage feedback must trigger client-only hit-reaction animation");
assert.ok(combatVisualRegistry.includes("CurrentView==CameraPerspectiveController.ViewMode.FirstPerson"),
  "First-person weapon models must only appear for the local first-person camera");
assert.ok(combatVisualRegistry.includes("firstPersonWeaponBindings") &&
  combatVisualRegistry.includes("ResolveWeaponPrefab"),
  "First-person weapon models must support per-weapon prefab bindings with cosmetic fallback");
assert.ok(cosmeticGhostRegistrySource.includes("SetPlayerVisualVisible") &&
  cosmeticGhostRegistrySource.includes("TriggerAnimator") &&
  cosmeticGhostRegistrySource.includes("ResolveWeaponPrefab"),
  "Combat visuals must reuse the existing cosmetic Ghost proxy and weapon attachments");
assert.ok(combatVisualSystem.includes("if(!eventStates.TryGetValue") &&
  combatVisualSystem.includes("ShotSequence=weapon.ShotSequence"),
  "Newly observed Ghosts must baseline event counters rather than replay historical combat effects");
assert.ok(combatVisualSystem.includes("UpdateAfter(typeof(RECONCosmeticGhostPresentationSystem))"),
  "Combat effects must run after cosmetic proxies and weapon attachments are synchronized");
assert.ok(combatVisualRegistry.includes("!isLocal||firstPersonWeaponSocket==null||!firstPerson||weaponType<=0"),
  "First-person viewmodels must remain hidden when the selected slot is empty");


const graphicsQuality = readFileSync(
  "Assets/Scripts/RECON/RECONAdaptiveGraphicsQuality.cs", "utf8");
const environmentProfile = readFileSync(
  "Assets/Scripts/RECON/RECONVisualEnvironmentProfile.cs", "utf8");
const realismSetup = readFileSync(
  "Assets/Editor/RECONRealismSceneSetup.cs", "utf8");
assert.ok(graphicsQuality.includes("Application.isBatchMode") &&
  graphicsQuality.includes("QualitySettings.shadowDistance") &&
  graphicsQuality.includes("QualitySettings.lodBias"),
  "Adaptive graphics must tune client quality and disable itself for batch servers");
assert.ok(graphicsQuality.includes("degradeAfterSeconds") &&
  graphicsQuality.includes("recoverAfterSeconds") &&
  graphicsQuality.includes("Application.targetFrameRate"),
  "Mobile quality adaptation must use hysteresis and an explicit frame-rate target");
assert.ok(graphicsQuality.includes("QualitySettings.streamingMipmapsActive") &&
  graphicsQuality.includes("QualitySettings.antiAliasing") &&
  graphicsQuality.includes("QualitySettings.shadowCascades"),
  "Graphics tiers must tune texture streaming, antialiasing and shadow cost");
assert.ok(environmentProfile.includes("RenderSettings.ambientMode=AmbientMode.Trilight") &&
  environmentProfile.includes("RenderSettings.fogDensity") &&
  environmentProfile.includes("RenderSettings.reflectionIntensity"),
  "Environment profile must provide configurable ambient light, atmospheric depth and reflections");
assert.ok(environmentProfile.includes("sun.colorTemperature=5600f") &&
  environmentProfile.includes("LightShadows.Soft"),
  "Sunlight baseline must use a physically grounded daylight color and soft shadows");
assert.ok(realismSetup.includes("RECONVisualEnvironmentProfile") &&
  realismSetup.includes("RECONAdaptiveGraphicsQuality"),
  "Editor setup must install both realism and adaptive quality components");


const worldGenerator = readFileSync("Assets/Editor/RECONWorldBlockoutGenerator.cs", "utf8");
assert.ok(worldGenerator.includes('MenuItem("RECON/World/Generate Terrain and Road Blockout")'),
  "The Unity editor must expose the world blockout generator");
assert.ok(worldGenerator.includes("BuildHeights") && worldGenerator.includes("Mathf.PerlinNoise"),
  "World generation must create deterministic multi-octave terrain heights");
assert.ok(worldGenerator.includes("Terrain.CreateTerrainGameObject") && worldGenerator.includes("TerrainData"),
  "The world blockout must create editable Unity terrain data");
assert.ok(worldGenerator.includes("MeshCollider") && worldGenerator.includes("RECON_Main_Road"),
  "The terrain-following road must have a gameplay collision surface");
assert.ok(worldGenerator.includes("North Ridge") && worldGenerator.includes("East Settlement") &&
  worldGenerator.includes("South Quarry") && worldGenerator.includes("West Outpost"),
  "The blockout must create named POI anchors");

const environmentDressing = readFileSync("Assets/Editor/RECONEnvironmentDressingTool.cs", "utf8");
assert.ok(environmentDressing.includes('MenuItem("RECON/World/Dress Terrain with Prefabs")'),
  "Unity Editor must expose the prefab-driven environment dressing tool");
assert.ok(environmentDressing.includes("TreePrototype") && environmentDressing.includes("SetTreeInstances"),
  "Vegetation must use Unity terrain tree instances rather than thousands of independent tree GameObjects");
assert.ok(environmentDressing.includes("GetSteepness") && environmentDressing.includes("NearRoad") && environmentDressing.includes("NearPoi"),
  "Vegetation and rocks must respect terrain slope, road and POI exclusion zones");
assert.ok(environmentDressing.includes("PrefabUtility.InstantiatePrefab") && environmentDressing.includes("POI_"),
  "Buildings and rock dressing must use user-assigned prefab assets and named POI anchors");

const buildingInterior = readFileSync("Assets/Editor/RECONBuildingInteriorGenerator.cs", "utf8");
assert.ok(buildingInterior.includes('MenuItem("RECON/World/Generate Enterable Building")'),
  "Unity Editor must expose the modular enterable building generator");
assert.ok(buildingInterior.includes("wallSegments") && buildingInterior.includes("floors") &&
  buildingInterior.includes("BuildPerimeter"),
  "Building generator must support segmented walls and configurable multi-floor layouts");
assert.ok(buildingInterior.includes("doorPrefab") && buildingInterior.includes("windowPrefab") &&
  buildingInterior.includes("stairPrefab"),
  "Building generator must support door, window and stair prefabs");
assert.ok(buildingInterior.includes("RECONDestructibleAuthoring") &&
  buildingInterior.includes("Kind 2"),
  "Building workflow must document the server-interactive destructible door contract");
assert.ok(buildingInterior.includes("PrefabUtility.InstantiatePrefab") &&
  buildingInterior.includes("PlaceFurniture"),
  "Building shell and furniture must be built from supplied prefabs");

const destructibleAuthoring = readFileSync("Assets/RECON/Entities/RECONDestructibleAuthoring.cs", "utf8");
const destructibleWeapon = readFileSync("Assets/RECON/Entities/RECONServerWeaponSystem.cs", "utf8");
const destructiblePresentation = readFileSync("Assets/RECON/Entities/RECONClientDestructionPresentationSystem.cs", "utf8");
const worldAudio = readFileSync("Assets/Scripts/RECON/RECONWorldAudioEmitter.cs", "utf8");
assert.ok(destructibleAuthoring.includes("SurfaceMaterial") && destructibleAuthoring.includes("DamageSequence") &&
  destructibleAuthoring.includes("DamageStage"),
  "Destructible Ghost must replicate surface material and damage progression");
assert.ok(destructibleWeapon.includes("prop.DamageSequence++") && destructibleWeapon.includes("prop.DamageStage"),
  "Only accepted server weapon hits may advance prop damage state");
assert.ok(destructiblePresentation.includes("ClientHasPresentedDamage") &&
  destructiblePresentation.includes("PlayPropDamageAt"),
  "Client must baseline replicated damage counters and present material impacts without replaying old events");
assert.ok(worldAudio.includes("materialDamageClips") && worldAudio.includes("damageStageVfxPrefabs") &&
  worldAudio.includes("PlayPropDamageAt"),
  "World audio emitter must support configurable material-specific impact audio and staged damage effects");

const penetrationWeapon = readFileSync("Assets/RECON/Entities/RECONServerWeaponSystem.cs", "utf8");
const penetrationAuthoring = readFileSync("Assets/RECON/Entities/RECONDestructibleAuthoring.cs", "utf8");
const penetrationBlast = readFileSync("Assets/RECON/Entities/RECONServerDestructibleSystem.cs", "utf8");
assert.ok(penetrationWeapon.includes("GetWeaponPenetrationPower") &&
  penetrationWeapon.includes("penetrationRemaining > resistance") &&
  penetrationWeapon.includes("damageMultiplier *= 0.68f"),
  "Server weapon hits must consume weapon-specific penetration energy and attenuate damage through penetrable props");
assert.ok(penetrationAuthoring.includes("PenetrationResistance") &&
  penetrationAuthoring.includes("penetrationResistance"),
  "Each destructible prefab must configure its server-replicated penetration resistance");
assert.ok(penetrationBlast.includes("other.DamageSequence++") &&
  penetrationBlast.includes("other.DamageStage"),
  "Explosive structural damage must advance the same replicated damage presentation state");

assert.ok(penetrationWeapon.includes("for (int pass = 0; pass < hits.Length; pass++)") &&
  penetrationWeapon.includes("lastFraction + 0.00001f") &&
  penetrationWeapon.includes("penetrationRemaining > resistance"),
  "Server raycast must process ordered hits and only pass through surfaces within remaining penetration energy");
assert.ok(penetrationWeapon.includes("SystemAPI.HasComponent<RECONDeployable>(hitEntity)") &&
  penetrationWeapon.includes("finalHitEntity = hitEntity"),
  "Deployable barricades and other non-penetrable blockers must stop the server ray");
assert.ok(penetrationWeapon.includes("damageMultiplier *= 0.68f") &&
  penetrationWeapon.includes("GetWeaponPenetrationPower"),
  "Penetration must attenuate downstream damage using server-selected weapon power");
assert.ok(penetrationAuthoring.includes("[GhostField] public float PenetrationResistance") &&
  penetrationAuthoring.includes("PenetrationResistance = Mathf.Max"),
  "Penetration resistance must be authored and replicated on destructible Ghosts");

const structuralWeapon = readFileSync("Assets/RECON/Entities/RECONServerWeaponSystem.cs", "utf8");
const structuralServer = readFileSync("Assets/RECON/Entities/RECONServerDestructibleSystem.cs", "utf8");
const structuralClient = readFileSync("Assets/RECON/Entities/RECONClientDestructionPresentationSystem.cs", "utf8");
const structuralAudio = readFileSync("Assets/Scripts/RECON/RECONWorldAudioEmitter.cs", "utf8");
assert.ok(structuralWeapon.includes("structuralEcb.RemoveComponent<PhysicsCollider>(hitEntity)") &&
  structuralWeapon.includes("structuralEcb.Playback(state.EntityManager)"),
  "Lethally damaged structural Ghosts must lose their server collider through a deferred command buffer");
assert.ok(structuralServer.includes("ecb.RemoveComponent<PhysicsCollider>(otherEntity)") &&
  structuralServer.includes("other.Kind != 4"),
  "Explosive structural damage must remove collision from destroyed non-explosive props while preserving barrel chain reactions");
assert.ok(structuralClient.includes("PlayStructuralCollapseAt(prop.Kind, position)"),
  "Clients must present collapse effects from the replicated destruction sequence");
assert.ok(structuralAudio.includes("collapseDustVfxPrefab") &&
  structuralAudio.includes("collapseDebrisVfxPrefab") &&
  structuralAudio.includes("PlayStructuralCollapseAt"),
  "World presentation must support optional dust and debris effects without client-side gameplay physics");

const collapseFragmentAudio = readFileSync("Assets/Scripts/RECON/RECONWorldAudioEmitter.cs", "utf8");
assert.ok(collapseFragmentAudio.includes("collapseFragmentPrefabs") &&
  collapseFragmentAudio.includes("maximumActiveCollapseFragments") &&
  collapseFragmentAudio.includes("collapseFragmentsPerEvent"),
  "Structural collapse must use a configurable, globally bounded fragment budget");
assert.ok(collapseFragmentAudio.includes("fragmentCollider.enabled = false") &&
  collapseFragmentAudio.includes("body.useGravity = true") &&
  collapseFragmentAudio.includes("DestroyCollapseFragmentAfter"),
  "Debris fragments must be short-lived client-only visual rigidbodies with gameplay collision disabled");
assert.ok(collapseFragmentAudio.includes("body.AddForce") &&
  collapseFragmentAudio.includes("body.AddTorque"),
  "Client debris fragments must receive a bounded visual impulse and spin");

const destructibleVisualRegistry = readFileSync("Assets/Scripts/RECON/RECONDestructibleVisualRegistry.cs", "utf8");
const destructibleVisualSystem = readFileSync("Assets/RECON/Entities/RECONClientDestructionPresentationSystem.cs", "utf8");
assert.ok(destructibleVisualRegistry.includes("damageStageVisualPrefabs") &&
  destructibleVisualRegistry.includes("intactVisualPrefab") &&
  destructibleVisualRegistry.includes("destroyedVisualPrefab") &&
  destructibleVisualRegistry.includes("maximumActiveVisuals"),
  "Destructible visual registry must support intact, staged replacement meshes, destroyed variants and a bounded visual budget");
assert.ok(destructibleVisualRegistry.includes("collider.enabled = false") &&
  destructibleVisualRegistry.includes("private void Update()") &&
  destructibleVisualRegistry.includes("using System.Collections.Generic;") &&
  destructibleVisualRegistry.includes("BeginFrame()") &&
  destructibleVisualRegistry.includes("EndFrame()"),
  "Destructible mesh proxies must be non-blocking and prune missing Unity objects");
assert.ok(destructibleVisualSystem.includes("WithEntityAccess()") &&
  destructibleVisualSystem.includes("PresentInitial(entity, prop.Kind") &&
  destructibleVisualSystem.includes("BeginFrame()") &&
  destructibleVisualSystem.includes("MarkSeen(entity)") &&
  destructibleVisualSystem.includes("EndFrame()") &&
  destructibleVisualSystem.includes("PresentDamage(entity, prop.Kind") &&
  destructibleVisualSystem.includes("PresentDestroyed(entity, prop.Kind"),
  "Client destruction presentation must initialize late-join visuals and drive mesh states from replicated damage and destruction events");

const specializedBreakAudio = readFileSync("Assets/Scripts/RECON/RECONWorldAudioEmitter.cs", "utf8");
const specializedBreakClient = readFileSync("Assets/RECON/Entities/RECONClientDestructionPresentationSystem.cs", "utf8");
assert.ok(specializedBreakAudio.includes("glassShatterClip") &&
  specializedBreakAudio.includes("glassShatterVfxPrefab") &&
  specializedBreakAudio.includes("PlayGlassShatterAt") &&
  specializedBreakAudio.includes("doorHingeBreakClip") &&
  specializedBreakAudio.includes("doorHingeBreakVfxPrefab") &&
  specializedBreakAudio.includes("PlayDoorHingeBreakAt"),
  "World presentation must expose distinct glass-shatter and door-hinge break audio/VFX hooks");
assert.ok(specializedBreakClient.includes("prop.SurfaceMaterial == 2 || prop.Kind == 3") &&
  specializedBreakClient.includes("PlayGlassShatterAt(position)") &&
  specializedBreakClient.includes("prop.Kind == 2") &&
  specializedBreakClient.includes("PlayDoorHingeBreakAt(position)"),
  "Only server-replicated destroyed glass and door Ghosts may trigger their specialized client break presentation");


const weakPointAuthoring = readFileSync("Assets/RECON/Entities/RECONDestructibleAuthoring.cs", "utf8");
const weakPointWeapon = readFileSync("Assets/RECON/Entities/RECONServerWeaponSystem.cs", "utf8");
assert.ok(weakPointAuthoring.includes("WeakPointLocalCenter") &&
  weakPointAuthoring.includes("WeakPointRadius") &&
  weakPointAuthoring.includes("WeakPointDamageMultiplier") &&
  weakPointAuthoring.includes("weakPointLocalCenter") &&
  weakPointAuthoring.includes("weakPointRadius"),
  "Destructible prefabs must expose optional local-space weak-point authoring and a configurable damage multiplier");
assert.ok(weakPointWeapon.includes("selectedHit.Position - propTransform.Position") &&
  weakPointWeapon.includes("math.distancesq(localHit, prop.WeakPointLocalCenter)") &&
  weakPointWeapon.includes("weaponConfig.Damage * damageMultiplier * weakPointMultiplier"),
  "Only the dedicated server's actual physics hit position may activate a destructible weak-point damage bonus");


const structuralAuthoring = readFileSync("Assets/RECON/Entities/RECONDestructibleAuthoring.cs", "utf8");
const structuralSystem = readFileSync("Assets/RECON/Entities/RECONServerDestructibleSystem.cs", "utf8");
assert.ok(structuralAuthoring.includes("StructuralNodeId") &&
  structuralAuthoring.includes("RequiredSupportNodeId") &&
  structuralAuthoring.includes("structuralNodeId") &&
  structuralAuthoring.includes("requiredSupportNodeId"),
  "Destructible prefabs must expose optional structural node/support links");
assert.ok(structuralSystem.includes("support.SupportFailureProcessed") &&
  structuralSystem.includes("dependent.RequiredSupportNodeId != support.StructuralNodeId") &&
  structuralSystem.includes("dependent.IsDestroyed = true") &&
  structuralSystem.includes("ecb.RemoveComponent<PhysicsCollider>"),
  "Only server simulation may propagate destroyed supports to explicitly linked structural sections and remove their collision");


const barricadeComponent = readFileSync("Assets/RECON/Entities/RECONPlayerComponents.cs", "utf8");
const barricadeWeapon = readFileSync("Assets/RECON/Entities/RECONServerWeaponSystem.cs", "utf8");
const barricadeServer = readFileSync("Assets/RECON/Entities/RECONServerDestructibleSystem.cs", "utf8");
const barricadeClient = readFileSync("Assets/RECON/Entities/RECONClientDestructionPresentationSystem.cs", "utf8");
assert.ok(barricadeComponent.includes("public int DamageSequence;") && barricadeComponent.includes("public byte DamageStage;") && barricadeComponent.includes("public bool IsDestroyed;"), "Deployable barricades must replicate staged damage and destroyed state");
assert.ok(barricadeWeapon.includes("barricade.DamageSequence++") && barricadeWeapon.includes("structuralEcb.RemoveComponent<PhysicsCollider>(hitEntity)") && barricadeWeapon.includes("barricade.DespawnRemaining = 0.65f"), "Server weapon hits must stage barricade damage and remove destroyed cover collision before delayed despawn");
assert.ok(barricadeServer.includes("deployable.DespawnRemaining -= SystemAPI.Time.DeltaTime") && barricadeServer.includes("ecb.DestroyEntity(deployableEntity)"), "Server must own bounded cleanup of destroyed barricade Ghosts");
assert.ok(barricadeClient.includes("deployable.ClientPresentedDamageSequence") && barricadeClient.includes("PlayPropDamageAt(1, deployable.DamageStage"), "Client presentation must play material damage effects from replicated barricade damage sequence");

const tacticalCamera = readFileSync("Assets/Scripts/RECON/RECONEntityThirdPersonCamera.cs", "utf8");
const tacticalMobileInput = readFileSync("Assets/Scripts/RECON/MobileInput.cs", "utf8");
const tacticalButtons = readFileSync("Assets/Scripts/RECON/MobileControlButton.cs", "utf8");
const tacticalHudBuilder = readFileSync("Assets/Editor/RECONMobileHUDBuilder.cs", "utf8");
assert.ok(tacticalCamera.includes("RECONPlayerMovementState") && tacticalCamera.includes("crouchCameraDrop") && tacticalCamera.includes("currentCameraHeight"), "ECS camera must lower smoothly using locally owned replicated crouch state");
assert.ok(tacticalCamera.includes("maximumLeanAngle") && tacticalCamera.includes("validatedLean") && tacticalCamera.includes("leanCameraOffset"), "ECS camera must support smoothed server-validated left/right shoulder lean with lateral camera offset");
assert.ok(tacticalMobileInput.includes("LeanLeftHeld") && tacticalMobileInput.includes("LeanRightHeld") && tacticalMobileInput.includes("LeanDirection"), "Mobile input must expose independent held lean controls");
assert.ok(tacticalButtons.includes("MobileControlAction.LeanLeft") && tacticalButtons.includes("MobileControlAction.LeanRight"), "Mobile control buttons must set and release both lean directions");
assert.ok(tacticalHudBuilder.includes('"LEAN L", MobileControlAction.LeanLeft') && tacticalHudBuilder.includes('"LEAN R", MobileControlAction.LeanRight'), "Generated mobile HUD must include both lean controls");
assert.equal((tacticalCamera.match(/private void OnDisable\(\)/g) || []).length, 1, "ECS camera must have one combined OnDisable lifecycle method");
assert.equal((tacticalButtons.match(/case MobileControlAction.SupplyDropInteract:/g) || []).length, 1, "Mobile control switch must not contain duplicate supply-drop cases");

const serverPeekComponents = readFileSync("Assets/RECON/Entities/RECONPlayerComponents.cs", "utf8");
const serverPeekMovement = readFileSync("Assets/RECON/Entities/RECONPlayerMovementSystems.cs", "utf8");
const serverPeekWeapon = readFileSync("Assets/RECON/Entities/RECONServerWeaponSystem.cs", "utf8");
const serverPeekCamera = readFileSync("Assets/Scripts/RECON/RECONEntityThirdPersonCamera.cs", "utf8");
assert.ok(serverPeekComponents.includes("public sbyte LeanDirection;") && serverPeekComponents.includes("[GhostField] public sbyte LeanDirection;"), "Lean input and replicated server movement state must exist");
assert.ok(serverPeekMovement.includes("input.ValueRW.LeanDirection") && serverPeekMovement.includes("movementState.LeanDirection = command.AimHeld"), "Server must clamp lean and require aim before accepting it");
assert.ok(serverPeekWeapon.includes("RefRW<RECONPlayerMovementState>") && serverPeekWeapon.includes("movementState.ValueRO.IsCrouching") && serverPeekWeapon.includes("acceptedLean") && serverPeekWeapon.includes("bodyRight *"), "Weapon muzzle origin must use server-approved lean and server-owned crouch state");
assert.ok(serverPeekCamera.includes("float targetLean = aiming ? validatedLean : 0f"), "Client camera lean must follow server-validated stance state");

const coverProbeWeapon = readFileSync("Assets/RECON/Entities/RECONServerWeaponSystem.cs", "utf8");
const coverProbeCamera = readFileSync("Assets/Scripts/RECON/RECONEntityThirdPersonCamera.cs", "utf8");
assert.ok(coverProbeWeapon.includes("HasNearbyCoverOnLeanSide") && coverProbeWeapon.includes("collisionWorld.CastRay(probe, ref hits)"), "Lean must require server-side nearby cover detection");
assert.ok(coverProbeWeapon.includes("distance >= 0.28f && distance <= 0.70f") && coverProbeWeapon.includes("acceptedLean = hasSideCover ? requestedLean : 0"), "Lean must be rejected when cover is absent or too close");
assert.ok(coverProbeWeapon.includes("movementState.ValueRW.LeanDirection = (sbyte)acceptedLean"), "Server must replicate the accepted lean state, not the raw client request");
assert.ok(coverProbeCamera.includes("validatedLean") && coverProbeCamera.includes("float targetLean = aiming ? validatedLean : 0f"), "Camera lean must follow server-validated lean state");

const coverSlideInput = readFileSync("Assets/RECON/Entities/RECONCharacterControllerInputSystem.cs", "utf8");
const coverSlideCamera = readFileSync("Assets/Scripts/RECON/RECONEntityThirdPersonCamera.cs", "utf8");
assert.ok(coverSlideInput.includes("ProjectMovementAlongCover") && coverSlideInput.includes("physicsWorld.CollisionWorld"), "Character-controller movement must query the physics world for nearby cover");
assert.ok(coverSlideInput.includes("candidate.Entity != playerEntity") && coverSlideInput.includes("candidate.SurfaceNormal"), "Cover movement must ignore the owning player and use the nearest surface normal");
assert.ok(coverSlideCamera.includes("if (entityManager.HasComponent<RECON.Entities.RECONPlayerMovementState>(localPlayerEntity))\\n            {"), "Camera movement-state reads must use a scoped block so crouch and validated lean compile and remain conditional");
assert.ok(coverSlideInput.includes("if (intoWall < 0f)") && coverSlideInput.includes("planarMove -= wallNormal * intoWall"), "Movement into a wall must be projected away while preserving movement along the surface");
