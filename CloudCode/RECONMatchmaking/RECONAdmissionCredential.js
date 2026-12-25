// RECON per-player admission credential issuer.
// Deploy as a Unity Cloud Code JavaScript script named RECONAdmissionCredential.
// Required integrations: Secret Manager; axios-1.6.
// Secret Manager secret: RECON_ADMISSION_HMAC_SECRET (32+ random bytes, shared only with the dedicated-server secret store).
// The caller's authenticated Player ID is authoritative. Never accept a player ID from params.
const axios = require("axios-1.6");
const crypto = require("crypto");

const MATCH_ID_PATTERN = /^[A-Za-z0-9_-]{1,50}$/;
const CREDENTIAL_TTL_SECONDS = 300;

function fail(message) {
  const error = new Error(message);
  error.name = "RECONAdmissionCredentialError";
  throw error;
}

function base64Url(buffer) {
  return buffer.toString("base64").replace(/=/g, "").replace(/\+/g, "-").replace(/\//g, "_");
}

function createCredential(secret, matchId, playerId, expiresAtUnixSeconds) {
  const payload = ["recon-admission-v1", matchId, playerId, String(expiresAtUnixSeconds)].join("|");
  const signature = crypto.createHmac("sha256", secret).update(payload, "utf8").digest();
  return "v1." + expiresAtUnixSeconds + "." + base64Url(signature);
}

module.exports = async ({ params, context, logger, secretManager }) => {
  const playerId = context && context.playerId;
  const matchId = params && params.matchId;
  if (!playerId) fail("An authenticated Unity player is required.");
  if (typeof matchId !== "string" || !MATCH_ID_PATTERN.test(matchId)) {
    fail("A valid assigned Matchmaker match ID is required.");
  }
  if (!context.projectId || !context.serviceToken) fail("Cloud Code service context is unavailable.");

  const secretRecord = await secretManager.getSecret("RECON_ADMISSION_HMAC_SECRET");
  const secret = secretRecord && secretRecord.value;
  if (typeof secret !== "string" || Buffer.byteLength(secret, "utf8") < 32) {
    fail("Admission credential signing is not configured.");
  }

  const url = "https://matchmaker.services.api.unity.com/v2/projects/" +
    encodeURIComponent(context.projectId) + "/matches/" +
    encodeURIComponent(matchId) + "/matchmaking-results";

  let results;
  try {
    const response = await axios.get(url, {
      timeout: 8000,
      headers: { Authorization: "Bearer " + context.serviceToken }
    });
    results = response.data;
  } catch (error) {
    logger.error("Unable to verify the assigned Matchmaker result.", {
      status: error.response && error.response.status,
      message: error.message
    });
    fail("The assigned match could not be verified. Please retry.");
  }

  if (!results || results.matchId !== matchId ||
      !results.matchProperties || !Array.isArray(results.matchProperties.players)) {
    fail("Matchmaker returned an invalid result for this match.");
  }

  const matchingPlayers = results.matchProperties.players.filter(
    (player) => player && player.id === playerId
  );
  if (matchingPlayers.length !== 1) {
    fail("The authenticated player is not uniquely assigned to this match.");
  }

  const expiresAtUnixSeconds = Math.floor(Date.now() / 1000) + CREDENTIAL_TTL_SECONDS;
  const credential = createCredential(secret, matchId, playerId, expiresAtUnixSeconds);

  // Never log the credential or signing secret.
  logger.info("Issued a short-lived RECON match admission credential.", {
    matchId: matchId,
    playerId: playerId,
    expiresAtUnixSeconds: expiresAtUnixSeconds
  });

  return {
    version: 1,
    matchId: matchId,
    playerId: playerId,
    expiresAtUnixSeconds: expiresAtUnixSeconds,
    credential: credential
  };
};

module.exports.params = {
  matchId: { type: "String", required: true }
};
