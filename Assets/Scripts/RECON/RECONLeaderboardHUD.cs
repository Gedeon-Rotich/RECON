using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace RECON
{
    [RequireComponent(typeof(Canvas))]
    public sealed class RECONLeaderboardHUD : MonoBehaviour
    {
        [SerializeField] private RECONLeaderboardClient client;
        private GameObject panel;
        private Dropdown categoryDropdown;
        private Text titleText, statusText;
        private RectTransform entriesContent;
        private bool isOpen;
        private string selectedCategory = "solo";

        private void Awake()
        {
            if (client == null) client = GetComponent<RECONLeaderboardClient>();
            if (client == null) client = gameObject.AddComponent<RECONLeaderboardClient>();
            Build();
            panel.SetActive(false);
        }
        private void OnEnable()
        {
            if (client != null) { client.OnLoaded += OnLoaded; client.OnError += OnError; }
        }
        private void OnDisable()
        {
            if (client != null) { client.OnLoaded -= OnLoaded; client.OnError -= OnError; }
        }
        public void Toggle() { SetVisible(!isOpen); }
        public void SetVisible(bool visible)
        {
            isOpen = visible;
            if (panel != null) panel.SetActive(visible);
            if (visible) Load();
        }
        private void Build()
        {
            RectTransform root = Rect("RECON_SeasonLeaderboard", transform);
            root.anchorMin = new Vector2(.06f,.04f); root.anchorMax = new Vector2(.94f,.96f);
            root.offsetMin = Vector2.zero; root.offsetMax = Vector2.zero;
            panel = root.gameObject;
            panel.AddComponent<Image>().color = new Color(.02f,.035f,.06f,.98f);
            VerticalLayoutGroup layout = panel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(20,20,18,18); layout.spacing = 8;
            layout.childControlWidth = true; layout.childControlHeight = false;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            titleText = Text(root,"RECON // SEASON LEADERBOARD",24,42);
            categoryDropdown = Dropdown(root);
            categoryDropdown.onValueChanged.AddListener(i =>
            {
                selectedCategory = i == 0 ? "solo" : i == 1 ? "duo" : "squad";
                if (isOpen) Load();
            });
            statusText = Text(root,"LEADERBOARD: NOT LOADED",14,30);
            HorizontalLayoutGroup actions = Row(root,44);
            Button refresh = Button(actions.transform,"REFRESH",Load);
            Button close = Button(actions.transform,"CLOSE",() => SetVisible(false));
            GameObject scroll = new GameObject("LeaderboardScroll",typeof(RectTransform),typeof(Image),typeof(ScrollRect),typeof(LayoutElement));
            scroll.transform.SetParent(root,false);
            scroll.GetComponent<LayoutElement>().flexibleHeight=1;
            scroll.GetComponent<LayoutElement>().minHeight=150;
            scroll.GetComponent<Image>().color=new Color(.05f,.075f,.11f,1);
            GameObject viewport=new GameObject("Viewport",typeof(RectTransform),typeof(Image),typeof(Mask));
            viewport.transform.SetParent(scroll.transform,false);
            RectTransform vr=viewport.GetComponent<RectTransform>();
            vr.anchorMin=Vector2.zero; vr.anchorMax=Vector2.one; vr.offsetMin=Vector2.zero; vr.offsetMax=Vector2.zero;
            viewport.GetComponent<Image>().color=Color.white; viewport.GetComponent<Mask>().showMaskGraphic=false;
            GameObject content=new GameObject("Content",typeof(RectTransform),typeof(VerticalLayoutGroup),typeof(ContentSizeFitter));
            content.transform.SetParent(viewport.transform,false);
            entriesContent=content.GetComponent<RectTransform>();
            entriesContent.anchorMin=new Vector2(0,1); entriesContent.anchorMax=Vector2.one;
            entriesContent.pivot=new Vector2(.5f,1); entriesContent.sizeDelta=Vector2.zero;
            VerticalLayoutGroup rows=content.GetComponent<VerticalLayoutGroup>();
            rows.padding=new RectOffset(10,10,10,10); rows.spacing=6;
            rows.childControlWidth=true; rows.childControlHeight=true; rows.childForceExpandWidth=true;
            content.GetComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;
            ScrollRect sr=scroll.GetComponent<ScrollRect>(); sr.viewport=vr; sr.content=entriesContent;
            sr.horizontal=false; sr.vertical=true; sr.movementType=ScrollRect.MovementType.Clamped;
        }
        private async void Load()
        {
            if (!isOpen || client == null) return;
            if (client.IsLoading) { statusText.text="LEADERBOARD: REQUEST IN PROGRESS"; return; }
            string season=DateTime.UtcNow.ToString("yyyy-MM",CultureInfo.InvariantCulture);
            statusText.text="LOADING "+selectedCategory.ToUpperInvariant()+" · "+season;
            Clear();
            AddRow("Retrieving completed-match standings...");
            try { await client.LoadAsync(selectedCategory,season); }
            catch (Exception e) { OnError(e.Message); }
        }
        private void OnLoaded(RECONSeasonLeaderboardResponse board)
        {
            if (!isOpen || board==null) return;
            Clear();
            titleText.text="RECON // "+board.category.ToUpperInvariant()+" LEADERBOARD";
            statusText.text=board.season+" · TOP "+board.entries.Count+" · "+board.rankingPolicy;
            if (board.entries.Count==0) { AddRow("No completed ranked matches in this season yet."); return; }
            foreach (var entry in board.entries)
            {
                if (entry==null) continue;
                string id=string.IsNullOrEmpty(entry.playerId) ? "UNKNOWN PLAYER" :
                    entry.playerId.Length>12 ? entry.playerId.Substring(0,12)+"..." : entry.playerId;
                AddRow(string.Format(CultureInfo.InvariantCulture,
                    "#{0}  {1}\nWINS {2}  ·  MATCHES {3}  ·  TOP 5 {4}\nKILLS {5}  ·  AVG PLACE {6:0.00}  ·  DAMAGE {7:0}",
                    entry.rank,id,entry.victories,entry.matchesPlayed,entry.topFive,
                    entry.totalKills,entry.averagePlacement,entry.damageDealt));
            }
        }
        private void OnError(string message)
        {
            if (!isOpen) return;
            Clear(); statusText.text="LEADERBOARD: UNAVAILABLE";
            AddRow(string.IsNullOrWhiteSpace(message)?"Could not load standings. Try again.":message);
        }
        private void Clear() { for(int i=entriesContent.childCount-1;i>=0;i--) Destroy(entriesContent.GetChild(i).gameObject); }
        private void AddRow(string value)
        {
            RectTransform row=Rect("Entry",entriesContent);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight=78;
            row.gameObject.AddComponent<Image>().color=new Color(.09f,.14f,.2f,1);
            Text text=Text(row,value,14,76); text.alignment=TextAnchor.MiddleLeft;
        }
        private static RectTransform Rect(string name,Transform parent)
        {
            GameObject go=new GameObject(name,typeof(RectTransform)); go.transform.SetParent(parent,false); return go.GetComponent<RectTransform>();
        }
        private static Text Text(Transform parent,string value,int size,float height)
        {
            RectTransform rect=Rect("Text",parent); rect.anchorMin=Vector2.zero; rect.anchorMax=Vector2.one;
            rect.offsetMin=new Vector2(10,0); rect.offsetMax=new Vector2(-10,0);
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight=height;
            Text t=rect.gameObject.AddComponent<Text>(); t.text=value;
            t.font=Resources.GetBuiltinResource<Font>("Arial.ttf"); t.fontSize=size; t.color=Color.white;
            t.alignment=TextAnchor.MiddleLeft; t.horizontalOverflow=HorizontalWrapMode.Wrap;
            t.verticalOverflow=VerticalWrapMode.Overflow; return t;
        }
        private static HorizontalLayoutGroup Row(Transform parent,float height)
        {
            RectTransform rect=Rect("Actions",parent); rect.gameObject.AddComponent<LayoutElement>().preferredHeight=height;
            HorizontalLayoutGroup row=rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing=8; row.childControlWidth=true; row.childForceExpandWidth=true;
            row.childControlHeight=true; row.childForceExpandHeight=true; return row;
        }
        private static Button Button(Transform parent,string label,UnityEngine.Events.UnityAction action)
        {
            GameObject go=new GameObject("Button_"+label,typeof(RectTransform),typeof(Image),typeof(Button));
            go.transform.SetParent(parent,false); go.AddComponent<LayoutElement>().flexibleWidth=1;
            Image image=go.GetComponent<Image>(); image.color=new Color(.12f,.28f,.42f,1);
            Button button=go.GetComponent<Button>(); button.targetGraphic=image; button.onClick.AddListener(action);
            Text text=Text(go.transform,label,14,42); text.alignment=TextAnchor.MiddleCenter; return button;
        }
        private static Dropdown Dropdown(Transform parent)
        {
            GameObject go=new GameObject("LeaderboardCategory",typeof(RectTransform),typeof(Image),typeof(Dropdown),typeof(LayoutElement));
            go.transform.SetParent(parent,false); go.GetComponent<LayoutElement>().preferredHeight=44;
            Image bg=go.GetComponent<Image>(); bg.color=new Color(.1f,.16f,.22f,1);
            Dropdown dropdown=go.GetComponent<Dropdown>();
            Text caption=Text(go.transform,"SOLO",14,40); caption.alignment=TextAnchor.MiddleCenter;
            dropdown.captionText=caption;
            GameObject template=new GameObject("Template",typeof(RectTransform),typeof(Image),typeof(ScrollRect));
            template.transform.SetParent(go.transform,false); template.SetActive(false);
            RectTransform tr=template.GetComponent<RectTransform>(); tr.anchorMin=new Vector2(0,0); tr.anchorMax=new Vector2(1,0);
            tr.pivot=new Vector2(.5f,1); tr.sizeDelta=new Vector2(0,120);
            GameObject item=new GameObject("Item",typeof(RectTransform),typeof(Toggle));
            item.transform.SetParent(template.transform,false);
            Text itemText=Text(item.transform,"Option",14,36);
            dropdown.template=tr; dropdown.itemText=itemText;
            dropdown.options.Add(new Dropdown.OptionData("SOLO"));
            dropdown.options.Add(new Dropdown.OptionData("DUO"));
            dropdown.options.Add(new Dropdown.OptionData("SQUAD"));
            return dropdown;
        }
    }
}
