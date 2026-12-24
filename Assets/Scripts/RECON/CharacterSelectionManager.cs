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
        [Min(0f)] [SerializeField] private float previewRotationSpeed = 25f;

        private GameObject currentPreview;
        private int selectedIndex = -1;

        public int SelectedIndex => selectedIndex;
        public int OperatorCount => operators != null ? operators.Length : 0;

        public bool CanSelectOperator(int index)
        {
            return TryGetOperator(index, out Operator candidate) &&
                candidate.unlocked && candidate.characterPrefab != null;
        }

        public string SelectedOperatorName =>
            operators != null && selectedIndex >= 0 &&
            selectedIndex < operators.Length &&
            operators[selectedIndex] != null
                ? operators[selectedIndex].operatorName
                : string.Empty;

        public event Action<int> OnOperatorSelected;

        private void OnValidate()
        {
            previewRotationSpeed = Mathf.Max(0f, previewRotationSpeed);
        }

        public void SelectOperator(int index)
        {
            if (!TryGetOperator(index, out Operator selected) ||
                !selected.unlocked || selected.characterPrefab == null)
                return;

            selectedIndex = index;
            ClearPreview();

            if (previewPosition != null)
            {
                currentPreview = Instantiate(
                    selected.characterPrefab,
                    previewPosition.position,
                    previewPosition.rotation,
                    previewPosition
                );
            }

            OnOperatorSelected?.Invoke(selectedIndex);
        }

        public string GetOperatorName(int index)
        {
            return TryGetOperator(index, out Operator selected)
                ? selected.operatorName : string.Empty;
        }

        public void UnlockOperator(int index)
        {
            if (TryGetOperator(index, out Operator selected))
                selected.unlocked = true;
        }

        private bool TryGetOperator(int index, out Operator selected)
        {
            selected = null;

            if (operators == null || index < 0 || index >= operators.Length)
                return false;

            selected = operators[index];
            return selected != null;
        }

        private void Update()
        {
            if (currentPreview == null)
                return;

            currentPreview.transform.Rotate(
                Vector3.up,
                previewRotationSpeed * Time.deltaTime,
                Space.World
            );
        }

        public void ClearPreview()
        {
            if (currentPreview != null)
                Destroy(currentPreview);

            currentPreview = null;
        }

        private void OnDisable()
        {
            ClearPreview();
        }
    }
}