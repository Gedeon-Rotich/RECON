using System;
using System.Collections.Generic;
using UnityEngine;

namespace RECON
{
    /// <summary>
    /// Maps catalog item IDs and asset keys to imported visual roots. Attach to operator
    /// preview prefabs and configure the bindings in the Unity Inspector.
    /// </summary>
    public sealed class RECONCosmeticVisualRegistry : MonoBehaviour
    {
        [Serializable] public sealed class Binding
        {
            public string itemId;
            public string assetKey;
            public string slot;
            public GameObject visualRoot;
        }
        [SerializeField] private Binding[] bindings = Array.Empty<Binding>();

        public void ApplyEquipped(IReadOnlyList<RECONCosmeticEntry> items)
        {
            var active = new HashSet<string>(StringComparer.Ordinal);
            if (items != null)
                for (int i = 0; i < items.Count; i++)
                    if (items[i] != null && items[i].owned && items[i].equipped)
                        active.Add(items[i].assetKey);

            if (bindings == null) return;
            foreach (var binding in bindings)
                if (binding != null && binding.visualRoot != null)
                    binding.visualRoot.SetActive(!string.IsNullOrEmpty(binding.assetKey) && active.Contains(binding.assetKey));
        }

        public void ApplyReplicatedOperatorSkin(int cosmeticId)
        {
            if (bindings == null) return;
            foreach (var binding in bindings)
                if (binding != null && binding.visualRoot != null && binding.slot == "operator_skin")
                    binding.visualRoot.SetActive(RECON.Entities.RECONCosmeticId.Hash(binding.itemId) == cosmeticId && cosmeticId != 0);
        }
    }
}
