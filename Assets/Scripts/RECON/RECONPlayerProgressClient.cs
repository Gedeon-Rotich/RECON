using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using UnityEngine;

namespace RECON
{
 [Serializable] public sealed class RECONPlayerAchievementsResponse
 {public string playerId;public long matchesPlayed;public long victories;public double winRate;public long totalKills;public double totalDamageDealt;public List<RECONAchievementEntry> achievements;}
 [Serializable] public sealed class RECONAchievementEntry
 {public string code;public string title;public string description;public int highestTier;public long progress;public long nextTarget;public long unlockedAtUnixSeconds;}
 [Serializable] public sealed class RECONPlayerCosmeticsResponse
 {public string playerId;public List<RECONCosmeticEntry> items;}
 [Serializable] public sealed class RECONCosmeticEntry
 {public string itemId;public string slot;public string displayName;public string description;public string rarity;public int requiredLevel;public string assetKey;public bool owned;public bool equipped;}
 [Serializable] public sealed class RECONEquipCosmeticResponse
 {public bool equipped;public string playerId;public string slot;public string itemId;}

 public sealed class RECONPlayerProgressClient:MonoBehaviour
 {
  [SerializeField] private string moduleName="RECONPlayerProfileModule";
  public bool IsBusy{get;private set;}
  public event Action OnCosmeticEquipped;
  public async Task<RECONPlayerAchievementsResponse> LoadAchievementsAsync()
  {
   EnsureSignedIn();var r=await Call<RECONPlayerAchievementsResponse>("GetMyAchievements",new Dictionary<string,object>());
   if(r==null||r.playerId!=AuthenticationService.Instance.PlayerId||r.achievements==null||r.achievements.Count>20)
    throw new InvalidOperationException("Achievement data did not match the signed-in account.");return r;
  }
  public async Task<RECONPlayerCosmeticsResponse> LoadCosmeticsAsync()
  {
   EnsureSignedIn();var r=await Call<RECONPlayerCosmeticsResponse>("GetMyCosmetics",new Dictionary<string,object>());
   if(r==null||r.playerId!=AuthenticationService.Instance.PlayerId||r.items==null||r.items.Count>100)
    throw new InvalidOperationException("Inventory data did not match the signed-in account.");return r;
  }
  public async Task<RECONEquipCosmeticResponse> EquipCosmeticAsync(string itemId)
  {
   EnsureSignedIn();var r=await Call<RECONEquipCosmeticResponse>("EquipMyCosmetic",new Dictionary<string,object>{{"itemId",itemId}});
   if(r==null||!r.equipped||r.playerId!=AuthenticationService.Instance.PlayerId||r.itemId!=itemId)
    throw new InvalidOperationException("Cosmetic equip was not confirmed for this account.");OnCosmeticEquipped?.Invoke();return r;
  }
  private async Task<T> Call<T>(string endpoint,Dictionary<string,object> args)
  {
   if(IsBusy)throw new InvalidOperationException("Another profile request is running.");IsBusy=true;
   try{return await CloudCodeService.Instance.CallModuleEndpointAsync<T>(moduleName,endpoint,args);}
   finally{IsBusy=false;}
  }
  private static void EnsureSignedIn()
  {if(AuthenticationService.Instance==null||!AuthenticationService.Instance.IsSignedIn||string.IsNullOrWhiteSpace(AuthenticationService.Instance.PlayerId))
    throw new InvalidOperationException("Sign in before opening your RECON player profile.");}
 }
}
