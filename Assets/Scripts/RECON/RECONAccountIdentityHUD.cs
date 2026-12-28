using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace RECON
{
    [RequireComponent(typeof(Canvas))]
    public sealed class RECONAccountIdentityHUD : MonoBehaviour
    {
        private RECONAccountProfileClient client;
        private GameObject panel;
        private Text currentText, statusText;
        private InputField usernameInput;
        private Button checkButton, claimButton;
        private bool open;

        private void Awake()
        {
            client = GetComponent<RECONAccountProfileClient>();
            if (client == null) client = gameObject.AddComponent<RECONAccountProfileClient>();
            Build();
            panel.SetActive(false);
        }

        public void Toggle() => SetVisible(!open);
        public void SetVisible(bool value)
        {
            open = value;
            panel.SetActive(value);
            if (value)
            {
                panel.transform.SetAsLastSibling();
                _ = LoadProfile();
            }
        }

        private void Build()
        {
            var root = Rect("AccountIdentityPanel", transform);
            root.anchorMin = new Vector2(.12f,.16f); root.anchorMax = new Vector2(.88f,.84f);
            root.offsetMin = Vector2.zero; root.offsetMax = Vector2.zero;
            panel = root.gameObject;
            panel.AddComponent<Image>().color = new Color(.025f,.04f,.065f,.99f);
            var layout = panel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(24,24,20,20); layout.spacing = 12;
            layout.childControlWidth = true; layout.childControlHeight = false;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            AddText(root,"RECON // ACCOUNT IDENTITY",24,44,TextAnchor.MiddleCenter);
            currentText = AddText(root,"CALLSIGN: LOADING",18,42,TextAnchor.MiddleCenter);
            AddText(root,"Choose a unique permanent callsign. 3-16 characters.",14,32,TextAnchor.MiddleCenter);
            var inputRect = Rect("CallsignInput",root);
            inputRect.gameObject.AddComponent<LayoutElement>().preferredHeight=48;
            inputRect.gameObject.AddComponent<Image>().color = new Color(.1f,.14f,.2f,1f);
            usernameInput = inputRect.gameObject.AddComponent<InputField>();
            usernameInput.targetGraphic = inputRect.GetComponent<Image>();
            var textRect = Rect("Text",inputRect);
            textRect.anchorMin=Vector2.zero; textRect.anchorMax=Vector2.one;
            textRect.offsetMin=new Vector2(12,4); textRect.offsetMax=new Vector2(-12,-4);
            var inputText = textRect.gameObject.AddComponent<Text>();
            inputText.font=Resources.GetBuiltinResource<Font>("Arial.ttf");
            inputText.fontSize=20; inputText.color=Color.white; inputText.alignment=TextAnchor.MiddleLeft;
            usernameInput.textComponent=inputText; usernameInput.characterLimit=16;
            usernameInput.contentType=InputField.ContentType.Standard;
            statusText = AddText(root,"STATUS: CHECK A CALLSIGN",14,34,TextAnchor.MiddleCenter);
            var row = Rect("Actions",root);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight=48;
            var horizontal = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            horizontal.spacing=8; horizontal.childControlWidth=true; horizontal.childControlHeight=true;
            horizontal.childForceExpandWidth=true; horizontal.childForceExpandHeight=true;
            checkButton=AddButton(row,"CHECK",()=>_ = Check());
            claimButton=AddButton(row,"CLAIM CALLSIGN",()=>_ = Claim());
            AddButton(root,"CLOSE",()=>SetVisible(false));
        }

        private async Task LoadProfile()
        {
            statusText.text="STATUS: LOADING ACCOUNT...";
            try
            {
                var profile=await client.LoadMyProfileAsync();
                if (!open) return;
                currentText.text=profile.exists ? "CALLSIGN: "+profile.username : "CALLSIGN: NOT CLAIMED";
                statusText.text=profile.exists ? "STATUS: CALLSIGN PERMANENTLY CLAIMED" :
                    "STATUS: AVAILABLE TO CLAIM ONCE";
                claimButton.interactable=!profile.exists;
                checkButton.interactable=!profile.exists;
                if (profile.exists) usernameInput.text=profile.username;
            }
            catch(Exception ex) { if(open) statusText.text="STATUS: "+ex.Message; }
        }

        private async Task Check()
        {
            if(!open || client.IsBusy) return;
            statusText.text="STATUS: CHECKING...";
            try
            {
                var result=await client.CheckAvailabilityAsync(usernameInput.text);
                statusText.text="STATUS: "+result.reason;
                claimButton.interactable=result.valid && result.available;
            }
            catch(Exception ex) { statusText.text="STATUS: "+ex.Message; }
        }

        private async Task Claim()
        {
            if(!open || client.IsBusy) return;
            checkButton.interactable=false; claimButton.interactable=false;
            statusText.text="STATUS: CLAIMING CALLSIGN...";
            try
            {
                var profile=await client.ClaimCallsignAsync(usernameInput.text);
                currentText.text="CALLSIGN: "+profile.username;
                usernameInput.text=profile.username;
                statusText.text="STATUS: CALLSIGN CLAIMED PERMANENTLY";
            }
            catch(Exception ex)
            {
                statusText.text="STATUS: "+ex.Message;
                checkButton.interactable=true; claimButton.interactable=true;
            }
        }

        private static RectTransform Rect(string name,Transform parent)
        {
            var go=new GameObject(name,typeof(RectTransform)); go.transform.SetParent(parent,false);
            return go.GetComponent<RectTransform>();
        }
        private static Text AddText(Transform parent,string value,int size,float height,TextAnchor anchor)
        {
            var rect=Rect("Text",parent); rect.gameObject.AddComponent<LayoutElement>().preferredHeight=height;
            var text=rect.gameObject.AddComponent<Text>(); text.font=Resources.GetBuiltinResource<Font>("Arial.ttf");
            text.fontSize=size; text.color=Color.white; text.text=value; text.alignment=anchor;
            return text;
        }
        private static Button AddButton(Transform parent,string value,UnityEngine.Events.UnityAction action)
        {
            var rect=Rect(value,parent); rect.gameObject.AddComponent<LayoutElement>().preferredHeight=44;
            var image=rect.gameObject.AddComponent<Image>(); image.color=new Color(.12f,.28f,.42f,1f);
            var button=rect.gameObject.AddComponent<Button>(); button.targetGraphic=image; button.onClick.AddListener(action);
            var label=AddText(rect,value,14,40,TextAnchor.MiddleCenter); label.raycastTarget=false;
            return button;
        }
    }
}
