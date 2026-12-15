using TechnicalAssessment.Simulation.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace TechnicalAssessment.EditorTools
{
    /// <summary>
    /// Builds the screen-space UI for the motor test: a safe-area root, the instruction banner
    /// and the readings notepad. Sizes are in reference pixels for a 2400 x 1080 landscape phone
    /// (the canvas scales by height), chosen so body text is about 11 pt on a 6.5" screen.
    /// </summary>
    internal static class MotorTestUiBuilder
    {
        private static readonly Color PanelColor = new Color32(0x12, 0x16, 0x1C, 0xE0);
        private static readonly Color AccentColor = new Color32(0xF4, 0xC5, 0x42, 0xFF);
        private static readonly Color PaperColor = new Color32(0xFB, 0xF7, 0xEC, 0xFF);
        private static readonly Color PaperEdgeColor = new Color32(0xE2, 0xDA, 0xC6, 0xFF);
        private static readonly Color InkColor = new Color32(0x1F, 0x2C, 0x4A, 0xFF);
        private static readonly Color RuleColor = new Color32(0xBF, 0xD3, 0xEA, 0xFF);
        private static readonly Color RingColor = new Color32(0x4A, 0x4E, 0x55, 0xFF);
        private static readonly Color PassColor = new Color32(0x2E, 0x9E, 0x52, 0xFF);
        private static readonly Color FailColor = new Color32(0xD0, 0x45, 0x3A, 0xFF);
        private static readonly Color SubmitColor = new Color32(0x2F, 0x6F, 0xE4, 0xFF);
        private static readonly Color ToolColor = new Color32(0x12, 0x16, 0x1C, 0xD8);
        private static readonly Color ScrimColor = new Color32(0x05, 0x07, 0x0A, 0x99);
        private static readonly Color CardColor = new Color32(0x16, 0x1B, 0x22, 0xF5);

        internal struct Result
        {
            public Canvas Canvas;
            public RectTransform SafeArea;
            public InstructionPanelView Instructions;
            public NotepadView Notepad;
            public AssessmentPanelView Assessment;
            public ResultPanelView ResultCard;
            public ToolbarView Toolbar;
        }

        internal static Result Build(int notepadRows)
        {
            Sprite rounded = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            Sprite knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");

            var canvasGo = new GameObject("UI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(2400f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;

            RectTransform safe = Rect("SafeArea", canvasGo.transform);
            Stretch(safe);
            safe.gameObject.AddComponent<SafeAreaFitter>();

            return new Result
            {
                Canvas = canvas,
                SafeArea = safe,
                Instructions = BuildInstructionPanel(safe, rounded),
                Notepad = BuildNotepad(safe, rounded, knob, notepadRows),
                Toolbar = BuildToolbar(safe, rounded),
                Assessment = BuildAssessmentPanel(safe, rounded),
                // Last, so the result card (and its touch-blocking scrim) sits above everything.
                ResultCard = BuildResultCard(safe, rounded),
            };
        }

        private static InstructionPanelView BuildInstructionPanel(RectTransform parent, Sprite rounded)
        {
            RectTransform panel = Rect("InstructionPanel", parent);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 1f);
            panel.pivot = new Vector2(0.5f, 1f);
            panel.sizeDelta = new Vector2(980f, 196f);
            panel.anchoredPosition = new Vector2(-170f, -22f);
            Image bg = panel.gameObject.AddComponent<Image>();
            bg.sprite = rounded;
            bg.type = Image.Type.Sliced;
            bg.color = PanelColor;
            bg.raycastTarget = false;

            TextMeshProUGUI step = Text("StepLabel", panel, 26f, AccentColor, FontStyles.Bold);
            Place(step.rectTransform, new Vector2(32f, -18f), new Vector2(-64f, 34f));
            step.characterSpacing = 6f;
            step.text = "STEP 1 OF 2";

            TextMeshProUGUI instruction = Text("Instruction", panel, 36f, Color.white, FontStyles.Normal);
            Place(instruction.rectTransform, new Vector2(32f, -54f), new Vector2(-64f, 92f));
            instruction.textWrappingMode = TextWrappingModes.Normal;
            instruction.text = "Place the RED probe on Wire A and the BLACK probe on Wire B.";

            TextMeshProUGUI feedback = Text("Feedback", panel, 28f, AccentColor, FontStyles.Bold);
            Place(feedback.rectTransform, new Vector2(32f, -148f), new Vector2(-64f, 38f));

            var view = panel.gameObject.AddComponent<InstructionPanelView>();
            var so = new SerializedObject(view);
            so.FindProperty("stepLabel").objectReferenceValue = step;
            so.FindProperty("instructionText").objectReferenceValue = instruction;
            so.FindProperty("feedbackText").objectReferenceValue = feedback;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        private static NotepadView BuildNotepad(RectTransform parent, Sprite rounded, Sprite knob, int rowCount)
        {
            // Always-active holder (runs the slide animation) with the paper as a child.
            RectTransform holder = Rect("Notepad", parent);
            holder.anchorMin = holder.anchorMax = new Vector2(0f, 0.5f);
            holder.pivot = new Vector2(0f, 0.5f);
            holder.sizeDelta = new Vector2(560f, 340f);
            holder.anchoredPosition = new Vector2(28f, 10f);

            RectTransform paper = Rect("Paper", holder);
            Stretch(paper);
            var group = paper.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            Image edge = paper.gameObject.AddComponent<Image>();
            edge.sprite = rounded;
            edge.type = Image.Type.Sliced;
            edge.color = PaperEdgeColor;
            edge.raycastTarget = false;

            RectTransform sheet = Rect("Sheet", paper);
            Stretch(sheet);
            sheet.offsetMin = new Vector2(3f, 6f);
            sheet.offsetMax = new Vector2(-3f, -3f);
            Image sheetImage = sheet.gameObject.AddComponent<Image>();
            sheetImage.sprite = rounded;
            sheetImage.type = Image.Type.Sliced;
            sheetImage.color = PaperColor;
            sheetImage.raycastTarget = false;

            // Spiral rings along the top edge.
            RectTransform rings = Rect("Rings", paper);
            rings.anchorMin = new Vector2(0f, 1f);
            rings.anchorMax = new Vector2(1f, 1f);
            rings.pivot = new Vector2(0.5f, 0.5f);
            rings.sizeDelta = new Vector2(-60f, 26f);
            rings.anchoredPosition = Vector2.zero;
            var ringLayout = rings.gameObject.AddComponent<HorizontalLayoutGroup>();
            ringLayout.spacing = 18f;
            ringLayout.childAlignment = TextAnchor.MiddleCenter;
            ringLayout.childControlWidth = ringLayout.childControlHeight = false;
            ringLayout.childForceExpandWidth = ringLayout.childForceExpandHeight = false;
            for (int i = 0; i < 12; i++)
            {
                RectTransform ring = Rect("Ring", rings);
                ring.sizeDelta = new Vector2(20f, 26f);
                Image img = ring.gameObject.AddComponent<Image>();
                img.sprite = knob;
                img.color = RingColor;
                img.raycastTarget = false;
            }

            TextMeshProUGUI title = Text("Title", paper, 24f, new Color32(0x8A, 0x82, 0x70, 0xFF), FontStyles.Bold);
            Place(title.rectTransform, new Vector2(30f, -36f), new Vector2(-60f, 32f));
            title.characterSpacing = 8f;
            title.text = "READINGS";

            RectTransform list = Rect("Rows", paper);
            list.anchorMin = new Vector2(0f, 1f);
            list.anchorMax = new Vector2(1f, 1f);
            list.pivot = new Vector2(0.5f, 1f);
            list.sizeDelta = new Vector2(-60f, rowCount * 60f);
            list.anchoredPosition = new Vector2(0f, -76f);
            var layout = list.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.spacing = 0f;

            var rows = new TMP_Text[rowCount];
            for (int i = 0; i < rowCount; i++)
            {
                RectTransform row = Rect("Row" + (i + 1), list);
                row.sizeDelta = new Vector2(0f, 60f);

                RectTransform rule = Rect("Rule", row);
                rule.anchorMin = new Vector2(0f, 0f);
                rule.anchorMax = new Vector2(1f, 0f);
                rule.pivot = new Vector2(0.5f, 0f);
                rule.sizeDelta = new Vector2(0f, 2f);
                Image ruleImage = rule.gameObject.AddComponent<Image>();
                ruleImage.color = RuleColor;
                ruleImage.raycastTarget = false;

                TextMeshProUGUI text = Text("Text", row, 36f, InkColor, FontStyles.Bold);
                Stretch(text.rectTransform);
                text.rectTransform.offsetMin = new Vector2(4f, 6f);
                text.alignment = TextAlignmentOptions.BottomLeft;
                text.text = "Wire A + Wire B - 300 Ω";
                rows[i] = text;
            }

            var view = holder.gameObject.AddComponent<NotepadView>();
            var so = new SerializedObject(view);
            so.FindProperty("panel").objectReferenceValue = paper;
            so.FindProperty("canvasGroup").objectReferenceValue = group;
            SerializedProperty rowArray = so.FindProperty("rows");
            rowArray.arraySize = rows.Length;
            for (int i = 0; i < rows.Length; i++) rowArray.GetArrayElementAtIndex(i).objectReferenceValue = rows[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        private static ToolbarView BuildToolbar(RectTransform parent, Sprite rounded)
        {
            RectTransform bar = Rect("Toolbar", parent);
            bar.anchorMin = bar.anchorMax = new Vector2(1f, 1f);
            bar.pivot = new Vector2(1f, 1f);
            bar.sizeDelta = new Vector2(580f, 92f);
            bar.anchoredPosition = new Vector2(-24f, -22f);
            var layout = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 16f;
            layout.childAlignment = TextAnchor.MiddleRight;
            layout.childControlWidth = layout.childControlHeight = false;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;

            Button reset = MakeButton("ResetProbesButton", bar, rounded, "RESET PROBES", new Vector2(320f, 92f), ToolColor, Color.white, 30f);
            Button restart = MakeButton("RestartButton", bar, rounded, "RESTART", new Vector2(220f, 92f), ToolColor, AccentColor, 30f);

            var view = bar.gameObject.AddComponent<ToolbarView>();
            var so = new SerializedObject(view);
            so.FindProperty("resetProbesButton").objectReferenceValue = reset;
            so.FindProperty("restartButton").objectReferenceValue = restart;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        private static AssessmentPanelView BuildAssessmentPanel(RectTransform parent, Sprite rounded)
        {
            // Always-active holder carrying the view; "Choices" is what gets shown and hidden.
            RectTransform holder = Rect("Assessment", parent);
            Stretch(holder);
            RectTransform root = Rect("Choices", holder);
            Stretch(root);

            // PASS / FAIL under the notepad (left), as in the reference.
            RectTransform row = Rect("PassFailRow", root);
            row.anchorMin = row.anchorMax = new Vector2(0f, 0.5f);
            row.pivot = new Vector2(0f, 1f);
            row.sizeDelta = new Vector2(560f, 116f);
            row.anchoredPosition = new Vector2(28f, -184f);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 24f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = layout.childControlHeight = false;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;

            Button pass = MakeButton("PassButton", row, rounded, "PASS", new Vector2(260f, 110f), PassColor, Color.white, 42f);
            Button fail = MakeButton("FailButton", row, rounded, "FAIL", new Vector2(260f, 110f), FailColor, Color.white, 42f);

            // SUBMIT bottom-right, clear of the probes resting on the table.
            Button submit = MakeButton("SubmitButton", root, rounded, "SUBMIT", new Vector2(360f, 116f), SubmitColor, Color.white, 42f);
            var submitRect = (RectTransform)submit.transform;
            submitRect.anchorMin = submitRect.anchorMax = new Vector2(1f, 0f);
            submitRect.pivot = new Vector2(1f, 0f);
            submitRect.anchoredPosition = new Vector2(-28f, 28f);

            var view = holder.gameObject.AddComponent<AssessmentPanelView>();
            var so = new SerializedObject(view);
            so.FindProperty("root").objectReferenceValue = root.gameObject;
            AssignChoice(so.FindProperty("pass"), pass, PassColor);
            AssignChoice(so.FindProperty("fail"), fail, FailColor);
            so.FindProperty("submitButton").objectReferenceValue = submit;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        private static void AssignChoice(SerializedProperty choice, Button button, Color color)
        {
            choice.FindPropertyRelative("button").objectReferenceValue = button;
            choice.FindPropertyRelative("fill").objectReferenceValue = button.GetComponent<Image>();
            choice.FindPropertyRelative("outline").objectReferenceValue = button.GetComponent<Outline>();
            choice.FindPropertyRelative("label").objectReferenceValue = button.GetComponentInChildren<TMP_Text>(true);
            choice.FindPropertyRelative("color").colorValue = color;
        }

        private static ResultPanelView BuildResultCard(RectTransform parent, Sprite rounded)
        {
            RectTransform holder = Rect("ResultCard", parent);
            Stretch(holder);

            // Scrim covers the whole screen and blocks touches to the scene while the card is up.
            RectTransform root = Rect("Overlay", holder);
            Stretch(root);
            root.offsetMin = new Vector2(-400f, -400f);
            root.offsetMax = new Vector2(400f, 400f);
            Image scrim = root.gameObject.AddComponent<Image>();
            scrim.color = ScrimColor;
            scrim.raycastTarget = true;

            RectTransform card = Rect("Card", root);
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(820f, 430f);
            Image cardImage = card.gameObject.AddComponent<Image>();
            cardImage.sprite = rounded;
            cardImage.type = Image.Type.Sliced;
            cardImage.color = CardColor;

            RectTransform accent = Rect("Accent", card);
            accent.anchorMin = new Vector2(0f, 1f);
            accent.anchorMax = new Vector2(1f, 1f);
            accent.pivot = new Vector2(0.5f, 1f);
            accent.sizeDelta = new Vector2(-40f, 10f);
            accent.anchoredPosition = new Vector2(0f, -20f);
            Image accentImage = accent.gameObject.AddComponent<Image>();
            accentImage.sprite = rounded;
            accentImage.type = Image.Type.Sliced;
            accentImage.color = PassColor;
            accentImage.raycastTarget = false;

            TextMeshProUGUI title = Text("Title", card, 88f, PassColor, FontStyles.Bold);
            Place(title.rectTransform, new Vector2(40f, -58f), new Vector2(-80f, 120f));
            title.alignment = TextAlignmentOptions.Center;
            title.text = "Good Job!";

            TextMeshProUGUI detail = Text("Detail", card, 34f, new Color(0.82f, 0.85f, 0.9f), FontStyles.Normal);
            Place(detail.rectTransform, new Vector2(40f, -186f), new Vector2(-80f, 50f));
            detail.alignment = TextAlignmentOptions.Center;
            detail.text = "Your answer: PASS";

            Button restart = MakeButton("RestartButton", card, rounded, "RESTART", new Vector2(340f, 110f), SubmitColor, Color.white, 40f);
            var restartRect = (RectTransform)restart.transform;
            restartRect.anchorMin = restartRect.anchorMax = new Vector2(0.5f, 0f);
            restartRect.pivot = new Vector2(0.5f, 0f);
            restartRect.anchoredPosition = new Vector2(0f, 40f);

            var view = holder.gameObject.AddComponent<ResultPanelView>();
            var so = new SerializedObject(view);
            so.FindProperty("root").objectReferenceValue = root.gameObject;
            so.FindProperty("title").objectReferenceValue = title;
            so.FindProperty("detail").objectReferenceValue = detail;
            so.FindProperty("accentBar").objectReferenceValue = accentImage;
            so.FindProperty("restartButton").objectReferenceValue = restart;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        /// <summary>Rounded button with a centred label and an outline (used for the selected state).</summary>
        private static Button MakeButton(string name, Transform parent, Sprite rounded, string label, Vector2 size,
            Color fill, Color textColor, float fontSize)
        {
            RectTransform rect = Rect(name, parent);
            rect.sizeDelta = size;
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = rounded;
            image.type = Image.Type.Sliced;
            image.color = fill;
            var outline = rect.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 1f, 1f, 0f);
            outline.effectDistance = new Vector2(3f, -3f);

            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.95f, 0.95f, 0.95f);
            colors.pressedColor = new Color(0.78f, 0.78f, 0.78f);
            colors.selectedColor = Color.white;
            colors.fadeDuration = 0.06f;
            button.colors = colors;

            TextMeshProUGUI text = Text("Label", rect, fontSize, textColor, FontStyles.Bold);
            Stretch(text.rectTransform);
            text.alignment = TextAlignmentOptions.Center;
            text.characterSpacing = 4f;
            text.text = label;
            return button;
        }

        // ---------------------------------------------------------------- helpers

        private static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        /// <summary>Top-left anchored strip: x from the left edge, full width minus margins.</summary>
        private static void Place(RectTransform rect, Vector2 topLeft, Vector2 sizeDelta)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = topLeft;
            rect.sizeDelta = sizeDelta;
        }

        private static TextMeshProUGUI Text(string name, Transform parent, float size, Color color, FontStyles style)
        {
            RectTransform rect = Rect(name, parent);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.color = color;
            text.fontStyle = style;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.alignment = TextAlignmentOptions.TopLeft;
            return text;
        }
    }
}
