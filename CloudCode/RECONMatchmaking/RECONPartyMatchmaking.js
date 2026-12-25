// RECON trusted party matchmaking entry point.
// Deploy as a Unity Cloud Code JavaScript script named RECONPartyMatchmaking.
// Required Cloud Code service integrations: Lobby 1.2, Matchmaker 2.0, Cloud Save 1.4.
// The script uses the caller's authenticated Player ID; never accept a player list or ticket ID
// from the client as authority.

const { LobbyApi } = require("@unity-services/lobby-1.2");
const { TicketsApi } = require("@unity-services/matchmaker-2.0");
const { DataApi } = require("@unity-services/cloud-save-1.4");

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

async function startPartySearch({ params, context, logger }) {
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

  const existing = await readActiveTicket(dataApi, context.projectId, callerId);
  if (existing && existing.ticketId) {
    if (existing.partySessionId !== partySessionId) {
      fail("You already have an active matchmaking ticket for another party.");
    }
    return {
      accepted: true,
      alreadySearching: true,
      ticketId: existing.ticketId,
      queueName: existing.queueName || QUEUE_NAME
    };
  }

  const players = lobby.players.map((player, index) => ({
    id: player.id,
    customData: {
      partySessionId: partySessionId,
      partySlot: index,
      squadSize: squadSize,
      operatorId: String(propertyValue(player.data, "recon_operator") || "default")
    }
  }));

  // Service-account authorization is used by Cloud Code; impersonatedUserId attributes
  // ticket ownership to the authenticated party leader. All party members are in one ticket.
  const created = await ticketsApi.createTicket(callerId, {
    queueName: QUEUE_NAME,
    attributes: {
      gameMode: "battle-royale",
      platform: "android",
      partySize: playerIds.length,
      squadSize: squadSize
    },
    players: players
  });

  const ticketId = created && created.data && created.data.id;
  if (!ticketId) fail("Matchmaker did not return a ticket ID.");

  const record = {
    ticketId: ticketId,
    ownerPlayerId: callerId,
    hostPlayerId: callerId,
    partySessionId: partySessionId,
    playerIds: playerIds,
    queueName: QUEUE_NAME,
    createdAtUtc: new Date().toISOString()
  };

  try {
    await writeActiveTicket(dataApi, context.projectId, callerId, record);
  } catch (storageError) {
    // Avoid leaving a live, untracked ticket if persistence fails.
    try {
      await ticketsApi.deleteTicket(ticketId, callerId);
    } catch (rollbackError) {
      logger.error("Failed to roll back an untracked Matchmaker ticket.", {
        ticketId: ticketId,
        error: rollbackError.message
      });
    }
    throw storageError;
  }

  logger.info("RECON party matchmaking ticket created.", {
    partySize: playerIds.length,
    queueName: QUEUE_NAME
  });

  return {
    accepted: true,
    alreadySearching: false,
    ticketId: ticketId,
    queueName: QUEUE_NAME,
    partySize: playerIds.length
  };
}

async function cancelPartySearch({ params, context, logger }) {
  const callerId = context.playerId;
  if (!callerId) fail("An authenticated Unity player is required.");

  const lobbyApi = new LobbyApi(context);
  const ticketsApi = new TicketsApi(context);
  const dataApi = new DataApi(context);
  const partySessionId = params.partySessionId;
  const lobby = await getParty(lobbyApi, partySessionId);

  if (lobby.hostId !== callerId) fail("Only the current party leader can cancel matchmaking.");

  const record = await readActiveTicket(dataApi, context.projectId, callerId);
  if (!record || !record.ticketId) {
    return { cancelled: false, reason: "no-active-ticket" };
  }
  if (record.partySessionId !== partySessionId) {
    fail("The active ticket belongs to a different party session.");
  }

  if (record.hostPlayerId !== callerId) {
    fail("The active ticket was created by a different party leader. Resolve host migration before cancelling.");
  }

  await ticketsApi.deleteTicket(record.ticketId, callerId);
  await deleteActiveTicket(dataApi, context.projectId, callerId);

  logger.info("RECON party matchmaking ticket cancelled.", {
    partySize: Array.isArray(record.playerIds) ? record.playerIds.length : 0
  });
  return { cancelled: true };
}

async function getPartySearchStatus({ params, context }) {
  const callerId = context.playerId;
  if (!callerId) fail("An authenticated Unity player is required.");

  const lobbyApi = new LobbyApi(context);
  const ticketsApi = new TicketsApi(context);
  const dataApi = new DataApi(context);
  const partySessionId = params.partySessionId;
  const lobby = await getParty(lobbyApi, partySessionId);

  if (lobby.hostId !== callerId) fail("Only the current party leader can read matchmaking status.");

  const record = await readActiveTicket(dataApi, context.projectId, callerId);
  if (record && record.partySessionId !== partySessionId) fail("The active ticket belongs to a different party session.");
  if (!record || !record.ticketId) return { searching: false };

  const status = await ticketsApi.getTicketStatus(record.ticketId, record.hostPlayerId);
  return {
    searching: true,
    ticketId: record.ticketId,
    ticketStatus: status.data
  };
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
      default:
        fail("Unsupported action. Use start, cancel, or status.");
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
  partySessionId: { type: "String", required: true }
};
