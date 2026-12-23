using UnityEngine;
using UnityEngine.UI;

namespace Dreamrift.Tutorial
{
    /// <summary>
    /// Menyesuaikan RectTransform agar berada di dalam Screen.safeArea Android
    /// (mencegah Quest Tracker / tombol HUD tertutup notch atau punch-hole pada layar 16:9 & 20:9).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class AndroidSafeAreaAdapter : MonoBehaviour
    {
        private RectTransform rectTransform;
        private Rect lastSafeArea = Rect.zero;
        private Vector2Int lastScreenSize = Vector2Int.zero;

        private void Awake()
        {
            rectTransform = GetComponent<RectTransform>();
            ApplySafeArea();
        }

        private void Update()
        {
            if (lastSafeArea != Screen.safeArea ||
                lastScreenSize.x != Screen.width ||
                lastScreenSize.y != Screen.height)
            {
                ApplySafeArea();
            }
        }

        public void ApplySafeArea()
        {
            if (rectTransform == null || Screen.width <= 0 || Screen.height <= 0) return;

            Rect safeArea = Screen.safeArea;
            lastSafeArea = safeArea;
            lastScreenSize = new Vector2Int(Screen.width, Screen.height);

            Vector2 anchorMin = safeArea.position;
            Vector2 anchorMax = safeArea.position + safeArea.size;
            anchorMin.x /= Screen.width;
            anchorMin.y /= Screen.height;
            anchorMax.x /= Screen.width;
            anchorMax.y /= Screen.height;

            rectTransform.anchorMin = anchorMin;
            rectTransform.anchorMax = anchorMax;
        }
    }

    /// <summary>
    /// Efek highlight (pulsing scale + ring glow) dan opsional animasi geser jari (drag hint)
    /// untuk Virtual Joystick dan tombol Dash pada tutorial Android.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TutorialUIHighlight : MonoBehaviour
    {
        [Header("Pulse Settings")]
        [SerializeField] private float pulseSpeed = 4.5f;
        [SerializeField] private float pulseScaleAmount = 0.08f;
        [SerializeField] private Color highlightColor = new Color(1f, 0.88f, 0.35f, 0.9f);

        [Header("Optional Joystick Drag Hint")]
        [SerializeField] private bool showDragHint;
        [SerializeField] private float dragRadius = 42f;
        [SerializeField] private float dragSpeed = 2.6f;

        private Vector3 baseScale;
        private bool isHighlighting;
        private Image targetImage;
        private Color originalImageColor = Color.white;
        private RectTransform dragDotRect;
        private GameObject dragHintObject;

        private void Awake()
        {
            baseScale = transform.localScale;
            targetImage = GetComponent<Image>();
            if (targetImage != null)
                originalImageColor = targetImage.color;
        }

        public void SetHighlight(bool active, bool enableDragHint = false)
        {
            isHighlighting = active;
            showDragHint = active && enableDragHint;

            if (!active)
            {
                transform.localScale = baseScale;
                if (targetImage != null)
                    targetImage.color = originalImageColor;
                if (dragHintObject != null)
                    dragHintObject.SetActive(false);
                return;
            }

            if (showDragHint)
                EnsureDragHintVisual();

            if (dragHintObject != null)
                dragHintObject.SetActive(showDragHint);
        }

        private void Update()
        {
            if (!isHighlighting) return;

            float wave = (Mathf.Sin(Time.unscaledTime * pulseSpeed) + 1f) * 0.5f;
            float scaleFactor = 1f + wave * pulseScaleAmount;
            transform.localScale = baseScale * scaleFactor;

            if (targetImage != null)
            {
                targetImage.color = Color.Lerp(originalImageColor, highlightColor, wave * 0.45f);
            }

            if (showDragHint && dragDotRect != null)
            {
                float angle = Time.unscaledTime * dragSpeed;
                dragDotRect.anchoredPosition = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * dragRadius;
            }
        }

        private void OnDisable()
        {
            transform.localScale = baseScale;
            if (targetImage != null)
                targetImage.color = originalImageColor;
            if (dragHintObject != null)
                dragHintObject.SetActive(false);
        }

        private void EnsureDragHintVisual()
        {
            if (dragHintObject != null) return;

            dragHintObject = new GameObject("Tutorial_DragPointer", typeof(RectTransform), typeof(Image));
            dragHintObject.transform.SetParent(transform, false);
            dragDotRect = dragHintObject.GetComponent<RectTransform>();
            dragDotRect.anchorMin = new Vector2(0.5f, 0.5f);
            dragDotRect.anchorMax = new Vector2(0.5f, 0.5f);
            dragDotRect.sizeDelta = new Vector2(28f, 28f);

            Image img = dragHintObject.GetComponent<Image>();
            img.color = highlightColor;
            img.raycastTarget = false;
        }
    }
}
