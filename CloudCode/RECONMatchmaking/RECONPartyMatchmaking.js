// RECON trusted party matchmaking entry point.
// Deploy as a Unity Cloud Code JavaScript script named RECONPartyMatchmaking.
// Required Cloud Code service integrations: Lobby 1.2, Matchmaker 2.0, Cloud Save 1.4.
// The script uses the caller's authenticated Player ID; never accept a player list or ticket ID
// A Found ticket is not connection-ready until the recovery coordinator reports a fresh active server heartbeat.
// from the client as authority.

const { LobbyApi } = require("@unity-services/lobby-1.2");
const { TicketsApi } = require("@unity-services/matchmaker-2.0");
const { DataApi } = require("@unity-services/cloud-save-1.4");
const axios = require("axios-0.21");

const QUEUE_NAME = "recon-br-100";
const ACTIVE_TICKET_KEY = "activePartyTicket";
const PARTY_SERVICE_ID = "cloud-code";

function fail(message) {
  const error = new Error(message);
  error.name = "RECONMatchmakingError";
  throw error;
}

function propertyValue(container, key) {
  if (!container) return undefined;
  const property = container[key];
  if (property === undefined || property === null) return undefined;
  if (typeof property === "object" && Object.prototype.hasOwnProperty.call(property, "value")) {
    return property.value;
  }
  return property;
}

function isReady(player) {
  const raw = propertyValue(player.data, "recon_ready");
  return raw === true || raw === "true" || raw === 1 || raw === "1";
}


function publicIpv4PlacementHint(value) {
  if (typeof value !== "string" || value.length > 45) return null;
  const parts = value.split(".");
  if (parts.length !== 4) return null;
  const octets = parts.map((part) => {
    if (!/^(0|[1-9][0-9]{0,2})$/.test(part)) return -1;
    const number = Number(part);
    return number <= 255 ? number : -1;
  });
  if (octets.some((part) => part < 0)) return null;
  const [a, b, c] = octets;
  const blocked =
    a === 0 || a === 10 || a === 127 || a >= 224 ||
    (a === 100 && b >= 64 && b <= 127) ||
    (a === 169 && b === 254) ||
    (a === 172 && b >= 16 && b <= 31) ||
    (a === 192 && (b === 168 || (b === 0 && c === 0) || (b === 0 && c === 2) || (b === 88 && c === 99))) ||
    (a === 198 && (b === 18 || b === 19 || (b === 51 && c === 100))) ||
    (a === 203 && b === 0 && c === 113) ||
    (a === 255 && b === 255 && c === 255 && octets[3] === 255);
  return blocked ? null : octets.join(".");
}

function parseInteger(value, fallback) {
  const parsed = Number.parseInt(value, 10);
  return Number.isInteger(parsed) ? parsed : fallback;
}

function getStoredRecord(response) {
  const results = response && response.data && response.data.results;
  if (!Array.isArray(results)) return null;
  const item = results.find((entry) => entry.key === ACTIVE_TICKET_KEY);
  if (!item) return null;
  if (item.value && typeof item.value === "object") return item.value;
  if (typeof item.value === "string") {
    try { return JSON.parse(item.value); } catch (_) { return null; }
  }
  return null;
}

async function getParty(lobbyApi, partySessionId) {
  if (typeof partySessionId !== "string" ||
      !/^[A-Za-z0-9_-]{1,50}$/.test(partySessionId)) {
    fail("Invalid party session ID.");
  }

  const response = await lobbyApi.getLobby(partySessionId, PARTY_SERVICE_ID);
  const lobby = response && response.data;
  if (!lobby || !Array.isArray(lobby.players)) fail("Party session or roster not found.");
  if (lobby.players.length < 1 || lobby.players.length > 4) fail("Party size must be between one and four.");

  const ids = lobby.players.map((player) => player.id);
  if (ids.some((id) => typeof id !== "string" || id.length === 0) ||
      new Set(ids).size !== ids.length) {
    fail("Party roster contains an invalid or duplicate player identity.");
  }
  return lobby;
}

async function readActiveTicket(dataApi, projectId, partySessionId) {
  const response = await dataApi.getPrivateCustomItems(projectId, partySessionId, [ACTIVE_TICKET_KEY]);
  return getStoredRecord(response);
}

async function writeActiveTicket(dataApi, projectId, partySessionId, record) {
  await dataApi.setPrivateCustomItem(projectId, partySessionId, {
    key: ACTIVE_TICKET_KEY,
    value: record
  });
}

async function deleteActiveTicket(dataApi, projectId, partySessionId) {
  await dataApi.deletePrivateCustomItem(ACTIVE_TICKET_KEY, projectId, partySessionId);
}

function buildReservationIdentity(lobby, partySessionId, playerIds, squadSize, gameMode) {
  const roster = lobby.players.map((player) => ({
    id: player.id,
    operatorId: String(propertyValue(player.data, "recon_operator") || "default")
  })).sort((a, b) => a.id.localeCompare(b.id));
  const canonical = JSON.stringify({ partySessionId, gameMode, squadSize, queueName: QUEUE_NAME, roster });
  return canonical;
}

async function callReservationCoordinator(action, identity, extra, secretManager) {
  if (!secretManager || typeof secretManager.getSecret !== "function") fail("Matchmaking reservation secrets are not configured in Cloud Code.");
  const baseUrlSecret = await secretManager.getSecret("RECON_MATCHMAKING_API_URL");
  const apiTokenSecret = await secretManager.getSecret("RECON_MATCHMAKING_API_TOKEN");
  const baseUrl = baseUrlSecret && baseUrlSecret.value;
  const apiToken = apiTokenSecret && apiTokenSecret.value;
  if (typeof baseUrl !== "string" || !/^https:\/\//i.test(baseUrl) || typeof apiToken !== "string" || apiToken.length < 32)
    fail("Matchmaking reservation coordinator configuration is invalid.");
  const response = await axios.post(baseUrl.replace(/\/$/, "") + "/v1/matchmaking/reservations/" + action,
    Object.assign({}, identity, extra || {}), {
      timeout: 8000,
      headers: { Authorization: "Bearer " + apiToken, "Content-Type": "application/json" }
    });
  return response && response.data;
}

function isDefinitiveTicketRejection(error) {
  const status = error && error.response && error.response.status;
  return [400, 401, 403, 404, 422].includes(status);
}

async function startPartySearch({ params, context, logger, secretManager }) {
  const callerId = context.playerId;
  if (!callerId) fail("An authenticated Unity player is required.");
  const lobbyApi = new LobbyApi(context);
  const ticketsApi = new TicketsApi(context);
  const dataApi = new DataApi(context);
  const partySessionId = params.partySessionId;
  const lobby = await getParty(lobbyApi, partySessionId);
  if (lobby.hostId !== callerId) fail("Only the current party leader can start matchmaking.");
  if (!lobby.players.some((player) => player.id === callerId)) fail("Caller is not a member of this party.");
  const playerIds = lobby.players.map((player) => player.id);
  if (!lobby.players.every(isReady)) fail("Every party member must be ready before searching.");
  const gameMode = parseInteger(propertyValue(lobby.data, "recon_game_mode"), -1);
  const squadSize = parseInteger(propertyValue(lobby.data, "recon_squad_size"), -1);
  if (gameMode !== 0) fail("This queue currently supports Battle Royale only.");
  if (![1, 2, 4].includes(squadSize)) fail("Party session has an invalid squad-size setting.");
  if (playerIds.length > squadSize) fail("The party is larger than the selected squad size.");

  // Validate the entire placement roster before reserving/locking a ticket attempt.
  // Invalid consent or IP data must not strand a durable reservation in "creating".
  const players = lobby.players.map((player, index) => {
    // Each member publishes their own optional placement hint in their Lobby player data.
    // It is client-controlled and spoofable: placement only, never identity/admission proof.
    const playerIp = publicIpv4PlacementHint(propertyValue(player.data, "recon_placement_ip"));
    if (!playerIp) fail("Every party member must publish a valid public IPv4 placement hint before matchmaking.");
    return {
      id: player.id,
      customData: {
        partySessionId, partySlot: index, squadSize,
        operatorId: String(propertyValue(player.data, "recon_operator") || "default"),
        player_ip: playerIp
      }
    };
  });

  const identity = {
    environmentId: context.environmentId, hostPlayerId: callerId, partySessionId,
    rosterCanonical: buildReservationIdentity(lobby, partySessionId, playerIds, squadSize, gameMode)
  };
  if (!identity.environmentId) fail("Unity environment identity is missing from Cloud Code context.");
  const reservation = await callReservationCoordinator("reserve", identity, null, secretManager);
  if (reservation.status === "created" && reservation.ticketId)
    return { accepted: true, alreadySearching: true, ticketId: reservation.ticketId, queueName: QUEUE_NAME };
  if (reservation.status === "creating" || reservation.status === "uncertain")
    fail("A matchmaking ticket creation is being reconciled. Do not start another search yet.");
  if (reservation.status !== "reserved" || !reservation.reservationId || !reservation.reservationToken)
    fail("The matchmaking reservation could not be safely acquired.");

  await callReservationCoordinator("begin", identity, {
    reservationId: reservation.reservationId, reservationToken: reservation.reservationToken
  }, secretManager);

  let created;
  try {
    created = await ticketsApi.createTicket(callerId, {
      queueName: QUEUE_NAME,
      attributes: { gameMode: "battle-royale", platform: "android", partySize: playerIds.length, squadSize },
      players
    });
  } catch (createError) {
    try {
      await callReservationCoordinator(isDefinitiveTicketRejection(createError) ? "reject" : "uncertain",
        identity, { reservationId: reservation.reservationId, reservationToken: reservation.reservationToken }, secretManager);
    } catch (reservationError) {
      logger.error("Could not update reservation after Matchmaker create failure.", { error: reservationError.message });
    }
    throw createError;
  }

  const ticketId = created && created.data && created.data.id;
  if (!ticketId) {
    try {
      await callReservationCoordinator("uncertain", identity, {
        reservationId: reservation.reservationId, reservationToken: reservation.reservationToken
      }, secretManager);
    } catch (reservationError) {
      logger.error("Could not fence reservation after an unidentifiable Matchmaker response.", { error: reservationError.message });
    }
    fail("Matchmaker response did not contain a ticket ID; the reservation is locked for reconciliation.");
  }

  let completed = false;
  for (let attempt = 0; attempt < 2 && !completed; attempt++) {
    try {
      await callReservationCoordinator("complete", identity, {
        reservationId: reservation.reservationId, reservationToken: reservation.reservationToken, ticketId
      }, secretManager);
      completed = true;
    } catch (_) { /* retry, then inspect durable state */ }
  }
  if (!completed) {
    try {
      const check = await callReservationCoordinator("reserve", identity, null, secretManager);
      completed = check.status === "created" && check.ticketId === ticketId;
    } catch (_) { /* coordinator may be unavailable */ }
  }
  if (!completed) {
    try {
      await callReservationCoordinator("uncertain", identity, {
        reservationId: reservation.reservationId, reservationToken: reservation.reservationToken
      }, secretManager);
    } catch (reservationError) {
      logger.error("Could not confirm matchmaking reservation after ticket creation.", { error: reservationError.message });
    }
    fail("A Matchmaker ticket may exist, but its reservation could not be confirmed. Search is locked for reconciliation.");
  }

  const record = {
    ticketId, ownerPlayerId: callerId, hostPlayerId: callerId, partySessionId,
    playerIds, queueName: QUEUE_NAME, createdAtUtc: new Date().toISOString()
  };
  try {
    await writeActiveTicket(dataApi, context.projectId, callerId, record);
  } catch (storageError) {
    logger.error("Active ticket is recorded by the coordinator; optional Cloud Save mirror failed.", { error: storageError.message });
  }
  logger.info("RECON party matchmaking ticket created.", { partySize: playerIds.length, queueName: QUEUE_NAME });
  return { accepted: true, alreadySearching: false, ticketId, queueName: QUEUE_NAME, partySize: playerIds.length };
}

async function cancelPartySearch({ params, context, logger, secretManager }) {
  const callerId = context.playerId;
  if (!callerId) fail("An authenticated Unity player is required.");
  const lobbyApi = new LobbyApi(context);
  const ticketsApi = new TicketsApi(context);
  const partySessionId = params.partySessionId;
  const lobby = await getParty(lobbyApi, partySessionId);
  if (lobby.hostId !== callerId) fail("Only the current party leader can cancel matchmaking.");
  const playerIds = lobby.players.map((player) => player.id);
  const squadSize = parseInteger(propertyValue(lobby.data, "recon_squad_size"), -1);
  const gameMode = parseInteger(propertyValue(lobby.data, "recon_game_mode"), -1);
  const identity = {
    environmentId: context.environmentId, hostPlayerId: callerId, partySessionId,
    rosterCanonical: buildReservationIdentity(lobby, partySessionId, playerIds, squadSize, gameMode)
  };
  const reservation = await callReservationCoordinator("status", identity, null, secretManager);
  if (reservation.status === "reserved" && reservation.reservationId && reservation.reservationToken) {
    await callReservationCoordinator("reject", identity, {
      reservationId: reservation.reservationId, reservationToken: reservation.reservationToken
    }, secretManager);
    return { cancelled: true, ticketDeleted: false, reason: "reservation-released-before-ticket-creation" };
  }
  if (reservation.status === "creating" || reservation.status === "uncertain")
    fail("Ticket creation has an uncertain outcome; reconciliation is required before cancellation.");
  if (reservation.status !== "created" || !reservation.ticketId)
    return { cancelled: false, reason: "no-active-ticket" };
  await ticketsApi.deleteTicket(reservation.ticketId, callerId);
  await callReservationCoordinator("release", identity, {
    reservationId: reservation.reservationId, ticketId: reservation.ticketId
  }, secretManager);
  logger.info("RECON party matchmaking ticket cancelled.", { partySize: playerIds.length });
  return { cancelled: true };
}


async function verifyPartyAssignment({ params, context, secretManager }) {
  const callerId = context.playerId;
  if (!callerId) fail("An authenticated Unity player is required.");
  const partySessionId = params.partySessionId;
  const lobbyApi = new LobbyApi(context);
  const ticketsApi = new TicketsApi(context);
  const lobby = await getParty(lobbyApi, partySessionId);
  if (!lobby.players.some((player) => player.id === callerId))
    fail("Only a current member of this party can verify its match assignment.");
  if (typeof params.matchId !== "string" || !/^[A-Za-z0-9_-]{1,50}$/.test(params.matchId))
    fail("A valid Matchmaker match ID is required.");

  const hostPlayerId = lobby.hostId;
  if (typeof hostPlayerId !== "string" || !lobby.players.some((player) => player.id === hostPlayerId))
    fail("The current party host could not be verified.");
  const playerIds = lobby.players.map((player) => player.id);
  const squadSize = parseInteger(propertyValue(lobby.data, "recon_squad_size"), -1);
  const gameMode = parseInteger(propertyValue(lobby.data, "recon_game_mode"), -1);
  const identity = {
    environmentId: context.environmentId,
    hostPlayerId,
    partySessionId,
    rosterCanonical: buildReservationIdentity(lobby, partySessionId, playerIds, squadSize, gameMode)
  };
  if (!identity.environmentId) fail("Unity environment identity is missing from Cloud Code context.");

  const reservation = await callReservationCoordinator("status", identity, null, secretManager);
  if (reservation.status !== "created" || !reservation.ticketId)
    return { verified: false, status: reservation.status || "none", message: "The party has no confirmed active Matchmaker ticket." };

  // The group ticket belongs to the party host. Cloud Code impersonates that
  // authenticated host when reading the ticket; no client-supplied ticket ID is accepted.
  const response = await ticketsApi.getTicketStatus(reservation.ticketId, hostPlayerId);
  const ticketStatus = response && response.data;
  if (!ticketStatus || !stringEquals(ticketStatus.status, "Found"))
    return { verified: false, status: ticketStatus && ticketStatus.status || "Searching", message: "Matchmaker has not confirmed a server assignment yet." };
  if (ticketStatus.matchId !== params.matchId)
    fail("The party session endpoint does not match the authenticated Matchmaker assignment.");
  if (!publicIpv4PlacementHint(ticketStatus.ip) ||
      !Number.isInteger(ticketStatus.port) || ticketStatus.port < 1 || ticketStatus.port > 65535)
    fail("Matchmaker returned an invalid public server endpoint.");

  // Matchmaker Found is not sufficient by itself: the dedicated server must
  // have registered a fresh heartbeat with the recovery coordinator.
  const live = await getLiveMatchAssignment(params.matchId, identity.environmentId, secretManager);
  if (live.status !== "active") {
    return {
      verified: false,
      status: live.status,
      message: live.status === "closed"
        ? "This match is closed."
        : "The dedicated server is not yet live. Waiting for a fresh server heartbeat."
    };
  }

  return {
    verified: true,
    status: "active",
    ticketId: reservation.ticketId,
    ticketStatus,
    serverGeneration: live.generation,
    serverIp: live.ip,
    serverPort: live.port
  };
}

async function getLiveMatchAssignment(matchId, environmentId, secretManager) {
  if (!secretManager || typeof secretManager.getSecret !== "function")
    fail("Match recovery lookup secrets are not configured in Cloud Code.");

  const tokenSecret = await secretManager.getSecret("RECON_RECOVERY_LOOKUP_API_TOKEN");
  const baseUrlSecret = await secretManager.getSecret("RECON_CHECKPOINT_API_URL");
  const token = tokenSecret && tokenSecret.value;
  const baseUrl = baseUrlSecret && baseUrlSecret.value;
  if (typeof token !== "string" || token.length < 32 ||
      typeof baseUrl !== "string" || !/^https:\/\//i.test(baseUrl))
    fail("Match recovery lookup configuration is invalid.");

  const url = baseUrl.replace(/\/$/, "") + "/v1/matches/" +
    encodeURIComponent(matchId) + "/recovery-assignment?environmentId=" +
    encodeURIComponent(environmentId);
  const response = await axios.get(url, {
    timeout: 8000,
    headers: { Authorization: "Bearer " + token },
    validateStatus: () => true
  });

  if (response.status === 404) return { status: "pending" };
  if (response.status < 200 || response.status >= 300)
    fail("The dedicated-server liveness check is temporarily unavailable.");

  const data = response.data;
  if (!data || data.matchId !== matchId || data.environmentId !== environmentId ||
      typeof data.status !== "string")
    fail("The recovery coordinator returned a mismatched match identity.");

  if (data.status !== "active") return { status: data.status };
  if (!Number.isInteger(data.generation) || data.generation < 1 ||
      !publicIpv4PlacementHint(data.ip) ||
      !Number.isInteger(data.port) || data.port < 1 || data.port > 65535)
    fail("The live dedicated-server assignment is invalid.");

  return {
    status: "active",
    generation: data.generation,
    ip: publicIpv4PlacementHint(data.ip),
    port: data.port
  };
}

function stringEquals(value, expected) {
  return typeof value === "string" && value.toLowerCase() === expected.toLowerCase();
}

async function getPartySearchStatus({ params, context, secretManager }) {
  const callerId = context.playerId;
  if (!callerId) fail("An authenticated Unity player is required.");
  const lobbyApi = new LobbyApi(context);
  const ticketsApi = new TicketsApi(context);
  const partySessionId = params.partySessionId;
  const lobby = await getParty(lobbyApi, partySessionId);
  if (lobby.hostId !== callerId) fail("Only the current party leader can read matchmaking status.");
  const playerIds = lobby.players.map((player) => player.id);
  const squadSize = parseInteger(propertyValue(lobby.data, "recon_squad_size"), -1);
  const gameMode = parseInteger(propertyValue(lobby.data, "recon_game_mode"), -1);
  const identity = {
    environmentId: context.environmentId, hostPlayerId: callerId, partySessionId,
    rosterCanonical: buildReservationIdentity(lobby, partySessionId, playerIds, squadSize, gameMode)
  };
  const reservation = await callReservationCoordinator("status", identity, null, secretManager);
  if (reservation.status === "creating" || reservation.status === "uncertain")
    return { searching: true, ticketCreationState: reservation.status, reconciliationRequired: true };
  if (reservation.status !== "created" || !reservation.ticketId)
    return { searching: false, reservationState: reservation.status || "none" };
  const status = await ticketsApi.getTicketStatus(reservation.ticketId, callerId);
  return { searching: true, ticketId: reservation.ticketId, ticketStatus: status.data };
}

module.exports = async (event) => {
  const { params, context, logger } = event;
  try {
    switch (params.action) {
      case "start":
        return await startPartySearch(event);
      case "cancel":
        return await cancelPartySearch(event);
      case "status":
        return await getPartySearchStatus(event);
      case "verifyAssignment":
        return await verifyPartyAssignment(event);
      default:
        fail("Unsupported action. Use start, cancel, status, or verifyAssignment.");
    }
  } catch (error) {
    logger.error("RECON matchmaking request rejected or failed.", {
      action: params && params.action,
      playerId: context && context.playerId,
      error: error.message
    });
    throw error;
  }
};

module.exports.params = {
  action: { type: "String", required: true },
  partySessionId: { type: "String", required: true },
  matchId: { type: "String", required: false }
};
