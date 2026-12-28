using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using UnityEngine;

namespace RECON
{
    [Serializable]
    public sealed class RECONPlayerMatchHistoryResponse
    {
        public string playerId;
        public List<RECONPlayerMatchHistoryEntry> matches;
        public int limit;
        public int offset;
    }

    [Serializable]
    public sealed class RECONPlayerMatchHistoryEntry
    {
        public string matchId;
        public string environmentId;
        public int matchSequence;
        public string winnerPlayerId;
        public int alivePlayers;
        public int participantsAtStart;
        public int squadId;
        public int kills;
        public double damageDealt;
        public double damageReceived;
        public int eliminationSequence;
        public bool wasEliminated;
        public bool wasConnected;
        public bool isWinner;
        public int placement;
        public long completedAtUnixSeconds;
    }

    /// <summary>
    /// Authenticated client access to the local player's completed-match history.
    /// Cloud Code derives identity from the signed-in Unity execution context.
    /// </summary>
    public sealed class RECONMatchHistoryClient : MonoBehaviour
    {
        [SerializeField] private string moduleName = "RECONAdmissionCredentialModule";
        [SerializeField] private string endpointName = "GetMyMatchHistory";

        public bool IsLoading { get; private set; }
        public event Action<RECONPlayerMatchHistoryResponse> OnHistoryLoaded;
        public event Action<string> OnHistoryError;

        public async Task<RECONPlayerMatchHistoryResponse> LoadMyHistoryAsync()
        {
            if (IsLoading)
                throw new InvalidOperationException("A match-history request is already running.");
            if (!AuthenticationService.Instance.IsSignedIn ||
                string.IsNullOrWhiteSpace(AuthenticationService.Instance.PlayerId))
                throw new InvalidOperationException("Sign in before loading match history.");

            IsLoading = true;
            try
            {
                // No player ID is sent. Cloud Code uses IExecutionContext.PlayerId.
                var args = new Dictionary<string, object>();
                var response = await CloudCodeService.Instance.CallModuleEndpointAsync<RECONPlayerMatchHistoryResponse>(
                    moduleName, endpointName, args);
                string authenticatedPlayerId = AuthenticationService.Instance.PlayerId;
                if (response == null || response.matches == null ||
                    !string.Equals(response.playerId, authenticatedPlayerId, StringComparison.Ordinal) ||
                    response.matches.Count > 20)
                    throw new InvalidOperationException("The match-history response did not match the signed-in player.");

                OnHistoryLoaded?.Invoke(response);
                return response;
            }
            catch (Exception exception)
            {
                OnHistoryError?.Invoke(exception.Message);
                throw;
            }
            finally
            {
                IsLoading = false;
            }
        }
    }
}
