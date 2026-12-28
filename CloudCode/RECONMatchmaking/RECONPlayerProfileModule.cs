using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;

namespace RECONAdmission
{
    public sealed class RECONPlayerProfileModule
    {
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };

        [CloudCodeFunction("GetMyPlayerProfile")]
        public async Task<RECONAccountProfileResponse> GetMyPlayerProfile(
            IExecutionContext context, IGameApiClient gameApiClient)
        {
            string playerId = RequirePlayer(context);
            using var response = await Send(context, gameApiClient, HttpMethod.Get,
                "/v1/profiles/" + Uri.EscapeDataString(playerId), null);
            if (!response.IsSuccessStatusCode)
                throw new Exception("Your RECON profile is temporarily unavailable.");
            var profile = JsonSerializer.Deserialize<RECONAccountProfileResponse>(
                await response.Content.ReadAsStringAsync(),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (profile == null || profile.playerId != playerId)
                throw new Exception("Profile service returned an invalid account identity.");
            return profile;
        }

        [CloudCodeFunction("GetMyAchievements")]
        public async Task<RECONPlayerAchievementsResponse> GetMyAchievements(IExecutionContext context,IGameApiClient gameApiClient)
        {
            string playerId=RequirePlayer(context);
            using var response=await Send(context,gameApiClient,HttpMethod.Get,"/v1/profiles/"+Uri.EscapeDataString(playerId)+"/achievements",null);
            if(!response.IsSuccessStatusCode)throw new Exception("Your RECON medals are temporarily unavailable.");
            var result=JsonSerializer.Deserialize<RECONPlayerAchievementsResponse>(await response.Content.ReadAsStringAsync(),
                new JsonSerializerOptions{PropertyNameCaseInsensitive=true});
            if(result==null||result.playerId!=playerId||result.achievements==null||result.achievements.Count>20)
                throw new Exception("Achievement service returned an invalid player profile.");
            return result;
        }
        [CloudCodeFunction("GetMyCosmetics")]
        public async Task<RECONPlayerCosmeticsResponse> GetMyCosmetics(IExecutionContext context,IGameApiClient gameApiClient)
        {
            string playerId=RequirePlayer(context);
            using var response=await Send(context,gameApiClient,HttpMethod.Get,"/v1/profiles/"+Uri.EscapeDataString(playerId)+"/cosmetics",null);
            if(!response.IsSuccessStatusCode)throw new Exception("Your RECON inventory is temporarily unavailable.");
            var result=JsonSerializer.Deserialize<RECONPlayerCosmeticsResponse>(await response.Content.ReadAsStringAsync(),
                new JsonSerializerOptions{PropertyNameCaseInsensitive=true});
            if(result==null||result.playerId!=playerId||result.items==null||result.items.Count>100)
                throw new Exception("Cosmetic inventory returned an invalid player profile.");
            return result;
        }
        [CloudCodeFunction("EquipMyCosmetic")]
        public async Task<RECONEquipCosmeticResponse> EquipMyCosmetic(IExecutionContext context,IGameApiClient gameApiClient,string itemId)
        {
            string playerId=RequirePlayer(context);
            if(string.IsNullOrWhiteSpace(itemId)||itemId.Length>64||!itemId.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_'))
                throw new Exception("Invalid cosmetic item.");
            using var response=await Send(context,gameApiClient,HttpMethod.Post,
                "/v1/profiles/"+Uri.EscapeDataString(playerId)+"/cosmetics/"+Uri.EscapeDataString(itemId)+"/equip","{}");
            string body=await response.Content.ReadAsStringAsync();
            if(response.StatusCode==HttpStatusCode.Conflict)throw new Exception("That cosmetic is locked or unavailable.");
            if(!response.IsSuccessStatusCode)throw new Exception("Could not equip that cosmetic.");
            var result=JsonSerializer.Deserialize<RECONEquipCosmeticResponse>(body,new JsonSerializerOptions{PropertyNameCaseInsensitive=true});
            if(result==null||!result.equipped||result.playerId!=playerId||result.itemId!=itemId)
                throw new Exception("Cosmetic equip response did not match this account.");
            return result;
        }

        [CloudCodeFunction("CheckMyCallsignAvailability")]
        public async Task<RECONCallsignAvailabilityResponse> CheckMyCallsignAvailability(
            IExecutionContext context, IGameApiClient gameApiClient, string username)
        {
            RequirePlayer(context);
            string normalized = NormalizeUsername(username);
            using var response = await Send(context, gameApiClient, HttpMethod.Get,
                "/v1/usernames/" + Uri.EscapeDataString(normalized) + "/availability", null);
            if (!response.IsSuccessStatusCode)
                throw new Exception("Callsign availability is temporarily unavailable.");
            var result = JsonSerializer.Deserialize<RECONCallsignAvailabilityResponse>(
                await response.Content.ReadAsStringAsync(),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (result == null) throw new Exception("Callsign service returned an invalid response.");
            return result;
        }

        [CloudCodeFunction("ClaimMyCallsign")]
        public async Task<RECONAccountProfileResponse> ClaimMyCallsign(
            IExecutionContext context, IGameApiClient gameApiClient, string username)
        {
            string playerId = RequirePlayer(context);
            string normalized = NormalizeUsername(username);
            using var response = await Send(context, gameApiClient, HttpMethod.Post,
                "/v1/profiles/" + Uri.EscapeDataString(playerId) + "/username",
                JsonSerializer.Serialize(new { username = normalized }));
            string body = await response.Content.ReadAsStringAsync();
            if (response.StatusCode == HttpStatusCode.Conflict)
                throw new Exception("That callsign is taken, or this account already has a permanent callsign.");
            if (!response.IsSuccessStatusCode)
                throw new Exception("Callsign could not be claimed. Check the format and try again.");
            var result = JsonSerializer.Deserialize<RECONAccountProfileResponse>(
                body, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (result == null || result.playerId != playerId || !result.claimed)
                throw new Exception("Profile service returned an invalid callsign claim.");
            return result;
        }

        private static string RequirePlayer(IExecutionContext context)
        {
            if (context == null || string.IsNullOrWhiteSpace(context.PlayerId) ||
                string.IsNullOrWhiteSpace(context.EnvironmentId))
                throw new Exception("Sign in with a Unity account before using RECON profiles.");
            return context.PlayerId;
        }

        private static string NormalizeUsername(string username)
        {
            string value = (username ?? "").Trim();
            if (value.Length is < 3 or > 16 || !char.IsAsciiLetterOrDigit(value[0]))
                throw new Exception("Callsigns must be 3-16 characters and start with a letter or number.");
            foreach (char c in value)
                if (!(char.IsAsciiLetterOrDigit(c) || c == '_'))
                    throw new Exception("Use only letters, numbers and underscores in your callsign.");
            return value;
        }

        private static async Task<HttpResponseMessage> Send(
            IExecutionContext context, IGameApiClient gameApiClient, HttpMethod method,
            string path, string body)
        {
            var tokenSecret = await gameApiClient.SecretManager.GetSecret(context, "RECON_RECOVERY_LOOKUP_API_TOKEN");
            var urlSecret = await gameApiClient.SecretManager.GetSecret(context, "RECON_CHECKPOINT_API_URL");
            string token = tokenSecret == null ? null : tokenSecret.Value;
            string baseUrl = urlSecret == null ? null : urlSecret.Value;
            if (string.IsNullOrWhiteSpace(token) || Encoding.UTF8.GetByteCount(token) < 32 ||
                !Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri) ||
                baseUri.Scheme != Uri.UriSchemeHttps)
                throw new Exception("RECON profile access is not configured in Cloud Code Secret Manager.");
            using var request = new HttpRequestMessage(method, baseUri.AbsoluteUri.TrimEnd('/') + path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            return await Http.SendAsync(request);
        }
    }

    public sealed class RECONAccountProfileResponse
    {
        public bool exists { get; set; }
        public bool claimed { get; set; }
        public string playerId { get; set; }
        public string username { get; set; }
        public long createdAtUnixSeconds { get; set; }
        public long updatedAtUnixSeconds { get; set; }
        public long totalXp { get; set; }
        public int accountLevel { get; set; }
        public long xpIntoLevel { get; set; }
        public long xpForNextLevel { get; set; }
    }

    public sealed class RECONCallsignAvailabilityResponse
    {
        public bool valid { get; set; }
        public bool available { get; set; }
        public string reason { get; set; }
    }
    public sealed class RECONPlayerAchievementsResponse
    {
        public string playerId { get; set; } public long matchesPlayed { get; set; } public long victories { get; set; }
        public double winRate { get; set; } public long totalKills { get; set; } public double totalDamageDealt { get; set; }
        public List<RECONAchievementEntry> achievements { get; set; }
    }
    public sealed class RECONAchievementEntry
    {
        public string code { get; set; } public string title { get; set; } public string description { get; set; }
        public int highestTier { get; set; } public long progress { get; set; } public long nextTarget { get; set; }
        public long unlockedAtUnixSeconds { get; set; }
    }
    public sealed class RECONPlayerCosmeticsResponse
    {
        public string playerId { get; set; } public List<RECONCosmeticEntry> items { get; set; }
    }
    public sealed class RECONCosmeticEntry
    {
        public string itemId { get; set; } public string slot { get; set; } public string displayName { get; set; }
        public string description { get; set; } public string rarity { get; set; } public int requiredLevel { get; set; }
        public string assetKey { get; set; } public bool owned { get; set; } public bool equipped { get; set; }
    }
    public sealed class RECONEquipCosmeticResponse
    {
        public bool equipped { get; set; } public string playerId { get; set; } public string slot { get; set; } public string itemId { get; set; }
    }

}
