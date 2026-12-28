using System;
using System.Globalization;
using Unity.Services.Authentication;
using UnityEngine;
using UnityEngine.UI;

namespace RECON
{
 [RequireComponent(typeof(Canvas))]
 public sealed class RECONPlayerProfileHUD:MonoBehaviour
 {
  private enum Tab{Overview,Medals,History,Armory}
  private RECONMatchHistoryClient history;private RECONAccountProfileClient account;private RECONPlayerProgressClient progress;
  private GameObject panel;private RectTransform content;private Text identity,status,summary;private bool open;private Tab selected;
  private void Awake()
  {
   history=GetComponent<RECONMatchHistoryClient>()??gameObject.AddComponent<RECONMatchHistoryClient>();
   account=GetComponent<RECONAccountProfileClient>()??gameObject.AddComponent<RECONAccountProfileClient>();
   progress=GetComponent<RECONPlayerProgressClient>()??gameObject.AddComponent<RECONPlayerProgressClient>();
   Build();panel.SetActive(false);
  }
  public void Toggle()=>SetVisible(!open);
  public void SetVisible(bool visible){open=visible;if(panel!=null)panel.SetActive(visible);if(visible){panel.transform.SetAsLastSibling();selected=Tab.Overview;_=LoadTab();}}
  private void Build()
  {
   var root=Rect("RECON_PlayerProfile",transform);root.anchorMin=new Vector2(.035f,.035f);root.anchorMax=new Vector2(.965f,.965f);root.offsetMin=Vector2.zero;root.offsetMax=Vector2.zero;
   panel=root.gameObject;panel.AddComponent<Image>().color=new Color(.018f,.03f,.05f,.99f);
   var layout=panel.AddComponent<VerticalLayoutGroup>();layout.padding=new RectOffset(18,18,16,16);layout.spacing=8;layout.childControlWidth=true;layout.childControlHeight=false;layout.childForceExpandWidth=true;layout.childForceExpandHeight=false;
   var title=Text(root,"RECON // OPERATOR DOSSIER",23,42);title.alignment=TextAnchor.MiddleCenter;
   identity=Text(root,"OPERATOR: AUTHENTICATING",15,30);summary=Text(root,"CAREER RECORD LOADING",14,54);
   var tabs=Row(root,44);Button(tabs.transform,"OVERVIEW",()=>OpenTab(Tab.Overview));Button(tabs.transform,"MEDALS",()=>OpenTab(Tab.Medals));
   Button(tabs.transform,"MATCHES",()=>OpenTab(Tab.History));Button(tabs.transform,"ARMORY",()=>OpenTab(Tab.Armory));
   status=Text(root,"PROFILE: LOADING",13,28);status.color=new Color(.55f,.82f,1f);
   var scroll=Rect("ProfileScroll",root);scroll.gameObject.AddComponent<LayoutElement>().flexibleHeight=1;scroll.gameObject.AddComponent<Image>().color=new Color(.045f,.065f,.09f,1f);
   var viewport=Rect("Viewport",scroll);viewport.anchorMin=Vector2.zero;viewport.anchorMax=Vector2.one;viewport.offsetMin=Vector2.zero;viewport.offsetMax=Vector2.zero;
   viewport.gameObject.AddComponent<Image>().color=Color.white;viewport.gameObject.AddComponent<Mask>().showMaskGraphic=false;
   content=Rect("Content",viewport);content.anchorMin=new Vector2(0,1);content.anchorMax=Vector2.one;content.pivot=new Vector2(.5f,1);content.sizeDelta=Vector2.zero;
   var body=content.gameObject.AddComponent<VerticalLayoutGroup>();body.padding=new RectOffset(10,10,10,10);body.spacing=8;body.childControlWidth=true;body.childControlHeight=true;body.childForceExpandWidth=true;body.childForceExpandHeight=false;
   content.gameObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;
   var sr=scroll.gameObject.AddComponent<ScrollRect>();sr.viewport=viewport;sr.content=content;sr.horizontal=false;sr.vertical=true;sr.movementType=ScrollRect.MovementType.Clamped;
   Button(root,"CLOSE PROFILE",()=>SetVisible(false));
  }
  private void OpenTab(Tab tab){if(open){selected=tab;_=LoadTab();}}
  private async System.Threading.Tasks.Task LoadTab()
  {
   if(!open)return;Clear();status.text="PROFILE: LOADING "+selected.ToString().ToUpperInvariant();
   try{
    var p=await account.LoadMyProfileAsync();if(!open)return;
    string name=p.exists&&!string.IsNullOrWhiteSpace(p.username)?p.username:"UNCLAIMED OPERATOR";
    string id=AuthenticationService.Instance!=null?AuthenticationService.Instance.PlayerId:"";
    identity.text="CALLSIGN: "+name+"  •  ID: "+(string.IsNullOrEmpty(id)?"--":id.Substring(0,Math.Min(12,id.Length)));
    summary.text="LEVEL "+p.accountLevel+"  •  "+p.totalXp.ToString("N0",CultureInfo.InvariantCulture)+" TOTAL XP  •  "+
      (p.xpForNextLevel>0?p.xpIntoLevel.ToString("N0")+"/"+p.xpForNextLevel.ToString("N0")+" TO NEXT":"MAX LEVEL");
    switch(selected){case Tab.Overview:await Overview();break;case Tab.Medals:await Medals();break;case Tab.History:await Matches();break;case Tab.Armory:await Armory();break;}
   }catch(Exception e){if(open){status.text="PROFILE SERVICE UNAVAILABLE";AddRow("Could not load this section. "+e.Message);}}
  }
  private async System.Threading.Tasks.Task<RECONPlayerAchievementsResponse> Career()
  {
   var c=await progress.LoadAchievementsAsync();summary.text=string.Format(CultureInfo.InvariantCulture,
    "MATCHES {0}  •  WINS {1}  •  WIN RATE {2:0.0}%\nTOTAL KILLS {3}  •  DAMAGE {4:0}",c.matchesPlayed,c.victories,c.winRate,c.totalKills,c.totalDamageDealt);return c;
  }
  private async System.Threading.Tasks.Task Overview()
  {
   var c=await Career();if(!open)return;status.text="CAREER OVERVIEW  •  MEDAL SHOWCASE";Section("CAREER PERFORMANCE");
   AddRow("MATCHES "+c.matchesPlayed+"  •  WINS "+c.victories+"  •  WIN RATE "+c.winRate.ToString("0.0",CultureInfo.InvariantCulture)+"%\nKILLS "+c.totalKills+"  •  DAMAGE "+c.totalDamageDealt.ToString("N0",CultureInfo.InvariantCulture));
   Section("MEDAL SHOWCASE");foreach(var m in c.achievements)Medal(m);
  }
  private async System.Threading.Tasks.Task Medals()
  {var c=await Career();if(!open)return;status.text="ACHIEVEMENTS  •  BRONZE / SILVER / GOLD";foreach(var m in c.achievements)Medal(m);}
  private async System.Threading.Tasks.Task Matches()
  {
   var h=await history.LoadMyHistoryAsync();if(!open)return;status.text="MATCH HISTORY  •  "+h.matches.Count+" COMPLETED MATCHES";
   int wins=0,kills=0;double damage=0;foreach(var m in h.matches){if(m==null)continue;if(m.isWinner)wins++;kills+=Math.Max(0,m.kills);damage+=Math.Max(0,m.damageDealt);}
   summary.text=string.Format(CultureInfo.InvariantCulture,"MATCHES {0}  •  WINS {1}  •  KILLS {2}  •  DAMAGE {3:0}",h.matches.Count,wins,kills,damage);
   if(h.matches.Count==0)AddRow("No completed matches yet. Your combat record will appear here.");
   foreach(var m in h.matches){if(m==null)continue;string date=m.completedAtUnixSeconds>0?DateTimeOffset.FromUnixTimeSeconds(m.completedAtUnixSeconds).ToLocalTime().ToString("dd MMM yyyy",CultureInfo.InvariantCulture):"DATE UNKNOWN";
    string place=m.placement>0?"PLACE #"+m.placement:"PLACE NOT YET CALCULATED";
    AddRow(string.Format(CultureInfo.InvariantCulture,"MATCH {0}  •  {1}  •  {2}\nKILLS {3}  •  DAMAGE {4:0}  •  SQUAD {5}\n{6}",m.matchSequence,m.isWinner?"VICTORY":m.wasEliminated?"ELIMINATED":"COMPLETED",place,m.kills,m.damageDealt,m.squadId,date));}
  }
  private async System.Threading.Tasks.Task Armory()
  {
   var inv=await progress.LoadCosmeticsAsync();if(!open)return;status.text="COSMETIC INVENTORY  •  OWNED ITEMS ARE EQUIPPABLE";
   int owned=0;foreach(var i in inv.items)if(i!=null&&i.owned)owned++;Section("OWNED COSMETICS "+owned+" / "+inv.items.Count);
   foreach(var i in inv.items)if(i!=null)Cosmetic(i);
  }
  private async void Equip(string id)
  {if(!open||progress.IsBusy)return;status.text="ARMORY: EQUIPPING...";try{await progress.EquipCosmeticAsync(id);await LoadTab();}catch(Exception e){status.text="ARMORY: "+e.Message;}}
  private void Medal(RECONAchievementEntry m)
  {
   if(m==null)return;string tier=m.highestTier switch{3=>"GOLD",2=>"SILVER",1=>"BRONZE",_=>"LOCKED"};
   string icon=m.highestTier switch{3=>"🥇",2=>"🥈",1=>"🥉",_=>"🔒"};
   string progressText=m.nextTarget>0?m.progress.ToString("N0")+"/"+m.nextTarget.ToString("N0"):m.progress.ToString("N0")+"  •  MAX TIER";
   AddRow(icon+"  "+m.title.ToUpperInvariant()+"  •  "+tier+"\n"+m.description+"\nPROGRESS "+progressText);
  }
  private void Cosmetic(RECONCosmeticEntry i)
  {
   var row=Rect("Cosmetic_"+i.itemId,content);row.gameObject.AddComponent<LayoutElement>().preferredHeight=86;row.gameObject.AddComponent<Image>().color=new Color(.08f,.12f,.17f,1f);
   var h=row.gameObject.AddComponent<HorizontalLayoutGroup>();h.padding=new RectOffset(10,10,5,5);h.spacing=8;h.childControlWidth=true;h.childControlHeight=true;h.childForceExpandWidth=false;h.childForceExpandHeight=true;
   var info=Rect("Info",row);info.gameObject.AddComponent<LayoutElement>().flexibleWidth=1;
   string state=i.equipped?"EQUIPPED":i.owned?"OWNED":"UNLOCKS AT LEVEL "+i.requiredLevel;
   Text(info,i.displayName+"  •  "+i.rarity.ToUpperInvariant()+"\n"+i.slot.ToUpperInvariant()+"  •  "+state+"\n"+i.description,12,76);
   if(i.owned&&!i.equipped)Button(row,"EQUIP",()=>Equip(i.itemId));
  }
  private void Section(string value){var t=Text(content,value,16,30);t.fontStyle=FontStyle.Bold;t.color=new Color(.45f,.78f,1f);}
  private void AddRow(string value){var r=Rect("ProfileEntry",content);r.gameObject.AddComponent<LayoutElement>().preferredHeight=76;r.gameObject.AddComponent<Image>().color=new Color(.08f,.12f,.17f,1f);Text(r,value,13,72);}
  private void Clear(){for(int i=content.childCount-1;i>=0;i--)Destroy(content.GetChild(i).gameObject);}
  private static RectTransform Rect(string n,Transform p){var g=new GameObject(n,typeof(RectTransform));g.transform.SetParent(p,false);return g.GetComponent<RectTransform>();}
  private static Text Text(Transform p,string value,int size,float height)
  {var r=Rect("Text",p);r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=new Vector2(10,0);r.offsetMax=new Vector2(-10,0);r.gameObject.AddComponent<LayoutElement>().preferredHeight=height;
   var t=r.gameObject.AddComponent<Text>();t.text=value;t.font=Resources.GetBuiltinResource<Font>("Arial.ttf");t.fontSize=size;t.color=Color.white;t.alignment=TextAnchor.MiddleLeft;t.horizontalOverflow=HorizontalWrapMode.Wrap;t.verticalOverflow=VerticalWrapMode.Overflow;return t;}
  private static HorizontalLayoutGroup Row(Transform p,float height){var r=Rect("Tabs",p);r.gameObject.AddComponent<LayoutElement>().preferredHeight=height;var h=r.gameObject.AddComponent<HorizontalLayoutGroup>();h.spacing=5;h.childControlWidth=true;h.childControlHeight=true;h.childForceExpandWidth=true;h.childForceExpandHeight=true;return h;}
  private static Button Button(Transform p,string label,UnityEngine.Events.UnityAction action)
  {var g=new GameObject("Button_"+label,typeof(RectTransform),typeof(Image),typeof(Button));g.transform.SetParent(p,false);g.AddComponent<LayoutElement>().flexibleWidth=1;var image=g.GetComponent<Image>();image.color=new Color(.12f,.28f,.42f,1f);var b=g.GetComponent<Button>();b.targetGraphic=image;b.onClick.AddListener(action);Text(g.transform,label,11,40).alignment=TextAnchor.MiddleCenter;return b;}
 }
}
