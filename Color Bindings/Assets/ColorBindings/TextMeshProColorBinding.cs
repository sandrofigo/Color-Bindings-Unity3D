using TMPro;
using UnityEditor;
using UnityEngine;

namespace ColorBindings
{
    public class TextMeshProColorBinding : ColorBindingBase
    {
        [SerializeField]
        private BindableColor color;

        [SerializeField]
        private bool overrideAlpha;

        [SerializeField]
        [AlphaOverride(nameof(overrideAlpha))]
        private float alpha = 1f;

        private TextMeshProUGUI text;

        protected override bool Initialize()
        {
            text = GetComponent<TextMeshProUGUI>();

            if (text == null)
            {
                Debug.LogError($"No {nameof(TextMeshProUGUI)} component found on '{gameObject.name}'!", gameObject);
                return false;
            }

            return true;
        }

        protected override void SetColor()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                Undo.RecordObject(text, nameof(TextMeshProUGUI));
                PrefabUtility.RecordPrefabInstancePropertyModifications(text);
            }
#endif

            text.color = GetColor(color, overrideAlpha, alpha);
        }

#if UNITY_EDITOR
        protected override void ClearColorInternal()
        {
            text.color = Color.clear;
        }

        private void OnValidate()
        {
            if (color != null)
                UpdateColor();
        }
#endif
    }
}