using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ColorBindings
{
    public class ImageColorBinding : ColorBindingBase
    {
        [SerializeField]
        private BindableColor color;

        [SerializeField]
        private bool overrideAlpha;

        [SerializeField]
        [AlphaOverride(nameof(overrideAlpha))]
        private float alpha = 1f;

        private Image image;

        protected override bool Initialize()
        {
            image = GetComponent<Image>();

            if (image == null)
            {
                Debug.LogError($"No {nameof(Image)} component found on '{gameObject.name}'", gameObject);
                return false;
            }

            return true;
        }

        protected override void SetColor()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                Undo.RecordObject(image, nameof(Image));
                PrefabUtility.RecordPrefabInstancePropertyModifications(image);
            }
#endif

            image.color = GetColor(color, overrideAlpha, alpha);
        }

#if UNITY_EDITOR
        protected override void ClearColorInternal()
        {
            image.color = Color.clear;
        }

        private void OnValidate()
        {
            if (color != null)
                UpdateColor();
        }
#endif
    }
}