using UnityEngine;

namespace PillarsAbove
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PillarGridGenerator))]
    public sealed class IslandDebugPanel : MonoBehaviour
    {
        private PillarGridGenerator grid;
        private IslandGenerationSettings draft;
        private string seedText;
        private bool open;
        private bool applying;
        private string status;

        private Rect ToggleRect => new Rect(Screen.width - 155f, 16f, 139f, 32f);
        private Rect PanelRect => new Rect(Mathf.Max(12f, Screen.width - 326f), 54f, 310f, 314f);

        public bool BlocksPointer
        {
            get
            {
                var mouse = Input.mousePosition;
                var point = new Vector2(mouse.x, Screen.height - mouse.y);
                return BlocksPointerAt(point);
            }
        }

        public bool BlocksPointerAt(Vector2 position) =>
            applying || ToggleRect.Contains(position) || (open && PanelRect.Contains(position));

        private void Awake()
        {
            grid = GetComponent<PillarGridGenerator>();
            LoadCurrentSettings();
        }

        private void Start()
        {
            if (grid.IslandSettings.Terraces) FrameIsland();
        }

        private void LoadCurrentSettings()
        {
            draft = grid.IslandSettings;
            seedText = grid.IslandSeed.ToString();
        }

        private void OnGUI()
        {
            if (GUI.Button(ToggleRect, open ? "Close island settings" : "Island settings"))
            {
                open = !open;
            }
            if (!open) return;

            var background = GUI.color;
            GUI.color = new Color(0.055f, 0.09f, 0.11f, 0.96f);
            GUI.DrawTexture(PanelRect, Texture2D.whiteTexture);
            GUI.color = background;
            var content = new Rect(PanelRect.x + 12f, PanelRect.y + 10f, PanelRect.width - 24f, PanelRect.height - 20f);
            GUILayout.BeginArea(content);
            GUILayout.Label("Island generation");
            GUILayout.BeginHorizontal();
            GUILayout.Label("Seed", GUILayout.Width(78f));
            seedText = GUILayout.TextField(seedText, 11);
            GUILayout.EndHorizontal();
            draft.Terraces = GUILayout.Toggle(draft.Terraces, " Terraced island");
            GUI.enabled = draft.Terraces && !applying;
            draft.Relief = Slider("Relief", draft.Relief, 3f, 18f);
            draft.Slope = Slider("Slope", draft.Slope, 0.5f, 2.5f);
            draft.Roughness = Slider("Roughness", draft.Roughness, 0f, 1f);

            var validSeed = int.TryParse(seedText, out var seed);
            var changed = validSeed && (seed != grid.IslandSeed || !draft.Equals(grid.IslandSettings));
            GUI.enabled = changed && !applying;
            if (GUILayout.Button("Regenerate island", GUILayout.Height(29f)))
            {
                StartCoroutine(ApplyAfterLayout(seed, draft));
            }
            GUI.enabled = !applying;
            if (GUILayout.Button("Reset draft")) LoadCurrentSettings();
            GUI.enabled = true;
            GUILayout.Label(!validSeed ? "Enter a whole-number seed." :
                status ?? "Edits apply when you regenerate. Regenerating removes placed blocks.");
            GUILayout.EndArea();
        }

        private static float Slider(string label, float value, float minimum, float maximum)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(78f));
            value = GUILayout.HorizontalSlider(value, minimum, maximum);
            GUILayout.Label(value.ToString("0.0"), GUILayout.Width(32f));
            GUILayout.EndHorizontal();
            return value;
        }

        private System.Collections.IEnumerator ApplyAfterLayout(int seed, IslandGenerationSettings settings)
        {
            applying = true;
            status = "Generating island...";
            yield return null;
            try
            {
                grid.RegenerateIsland(seed, settings);
                if (grid.IslandSettings.Terraces) FrameIsland();
                status = $"Generated seed {seed}.";
            }
            catch (System.Exception error)
            {
                Debug.LogException(error, this);
                status = "Generation failed. Details are in the Unity Console.";
            }
            finally
            {
                applying = false;
            }
        }

        private void FrameIsland()
        {
            var camera = Camera.main;
            if (camera != null && camera.TryGetComponent<V2OrbitCameraController>(out var orbit))
                orbit.FrameIsland(grid.transform.position, grid.WaterHeight, grid.PillarRadius);
        }
    }
}
