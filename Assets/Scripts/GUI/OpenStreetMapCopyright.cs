using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GIS.GUI {
    public class OpenStreetMapCopyright : MonoBehaviour {
        private Canvas _canvas;
        private TextMeshProUGUI _copyrightText;

        private void Awake() {
            CreateCopyrightUI();
        }

        private void CreateCopyrightUI() {
            GameObject canvasObj = new("OSMCopyrightCanvas");

            _canvas = canvasObj.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 9999;

            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;

            canvasObj.AddComponent<GraphicRaycaster>();

            GameObject bgObj = new("OSMCopyrightBG");
            bgObj.transform.SetParent(_canvas.transform, false);

            Image bg = bgObj.AddComponent<Image>();
            bg.color = new Color(1f, 1f, 1f, 0.85f);
            bg.raycastTarget = false;

            RectTransform bgRect = bgObj.GetComponent<RectTransform>();
            bgRect.anchorMin = new Vector2(1f, 0f);
            bgRect.anchorMax = new Vector2(1f, 0f);
            bgRect.pivot = new Vector2(1f, 0f);
            bgRect.sizeDelta = new Vector2(235f, 30f);
            bgRect.anchoredPosition = new Vector2(0f, 0f);

            GameObject textObj = new("OSMCopyright");
            textObj.transform.SetParent(bgObj.transform, false);

            _copyrightText = textObj.AddComponent<TextMeshProUGUI>();
            _copyrightText.text = "Map data from © OpenStreetMap";
            _copyrightText.fontSize = 15;
            _copyrightText.color = Color.black;
            _copyrightText.alignment = TextAlignmentOptions.MidlineRight;
            _copyrightText.raycastTarget = false;

            RectTransform textRect = textObj.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(6f, 0f);
            textRect.offsetMax = new Vector2(-6f, 0f);
        }
    }
}
