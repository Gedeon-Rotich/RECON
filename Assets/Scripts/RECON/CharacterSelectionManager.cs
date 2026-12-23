
using UnityEngine;
using System;

namespace RECON
{
    public class CharacterSelectionManager : MonoBehaviour
    {
        [Serializable]
        public class Operator
        {
            public string operatorName;
            public GameObject characterPrefab;
            public bool unlocked = true;
        }

        [Header("Available Operators")]
        [SerializeField] private Operator[] operators;

        [Header("Preview Settings")]
        [SerializeField] private Transform previewPosition;
        [SerializeField] private float previewRotationSpeed = 25f;

        private GameObject currentPreview;
        private int selectedIndex = -1;

        public int SelectedIndex => selectedIndex;

        public string SelectedOperatorName =>
            selectedIndex >= 0 &&
            selectedIndex < operators.Length
                ? operators[selectedIndex].operatorName
                : string.Empty;

        public event Action<int> OnOperatorSelected;

        public void SelectOperator(int index)
        {
            if (index < 0 || index >= operators.Length)
                return;

            Operator selected = operators[index];

            if (!selected.unlocked ||
                selected.characterPrefab == null)
                return;

            selectedIndex = index;

            if (currentPreview != null)
                Destroy(currentPreview);

            if (previewPosition != null)
            {
                currentPreview = Instantiate(
                    selected.characterPrefab,
                    previewPosition.position,
                    previewPosition.rotation
                );
            }

            OnOperatorSelected?.Invoke(selectedIndex);
        }

        public void UnlockOperator(int index)
        {
            if (index < 0 || index >= operators.Length)
                return;

            operators[index].unlocked = true;
        }

        private void Update()
        {
            if (currentPreview != null)
            {
                currentPreview.transform.Rotate(
                    Vector3.up,
                    previewRotationSpeed * Time.deltaTime
                );
            }
        }

        public void ClearPreview()
        {
            if (currentPreview != null)
                Destroy(currentPreview);

            currentPreview = null;
        }
    }
}
