using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using UnityEngine;

namespace RECON
{
    [Serializable]
    public sealed class RECONAccountProfileResponse
    {
        public bool exists;
        public bool claimed;
        public string playerId;
        public string username;
        public long createdAtUnixSeconds;
        public long updatedAtUnixSeconds;
        public long totalXp;
        public int accountLevel;
        public long xpIntoLevel;
        public long xpForNextLevel;
    }

    [Serializable]
    public sealed class RECONCallsignAvailabilityResponse
    {
        public bool valid;
        public bool available;
        public string reason;
    }

    public sealed class RECONAccountProfileClient : MonoBehaviour
    {
        [SerializeField] private string moduleName = "RECONPlayerProfileModule";
        public bool IsBusy { get; private set; }

        public async Task<RECONAccountProfileResponse> LoadMyProfileAsync()
        {
            EnsureSignedIn();
            return await Call<RECONAccountProfileResponse>("GetMyPlayerProfile", new Dictionary<string, object>());
        }

        public async Task<RECONCallsignAvailabilityResponse> CheckAvailabilityAsync(string username)
        {
            EnsureSignedIn();
            return await Call<RECONCallsignAvailabilityResponse>("CheckMyCallsignAvailability",
                new Dictionary<string, object> { { "username", username } });
        }

        public async Task<RECONAccountProfileResponse> ClaimCallsignAsync(string username)
        {
            EnsureSignedIn();
            var result = await Call<RECONAccountProfileResponse>("ClaimMyCallsign",
                new Dictionary<string, object> { { "username", username } });
            if (result == null || !result.claimed ||
                !string.Equals(result.playerId, AuthenticationService.Instance.PlayerId, StringComparison.Ordinal))
                throw new InvalidOperationException("The profile response did not match the signed-in account.");
            return result;
        }

        private async Task<T> Call<T>(string endpoint, Dictionary<string, object> args)
        {
            if (IsBusy) throw new InvalidOperationException("A profile request is already running.");
            IsBusy = true;
            try { return await CloudCodeService.Instance.CallModuleEndpointAsync<T>(moduleName, endpoint, args); }
            finally { IsBusy = false; }
        }

        private static void EnsureSignedIn()
        {
            if (AuthenticationService.Instance == null || !AuthenticationService.Instance.IsSignedIn ||
                string.IsNullOrWhiteSpace(AuthenticationService.Instance.PlayerId))
                throw new InvalidOperationException("Sign in before opening your RECON account profile.");
        }
    }
}
