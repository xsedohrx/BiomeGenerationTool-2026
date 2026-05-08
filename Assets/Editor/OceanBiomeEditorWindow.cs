#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;
using System.Collections.Generic;

/// <summary>
/// Custom editor window for the Ocean Biome Tool.
/// Open via: Window > Ocean Biome Tool
/// </summary>
public class OceanBiomeEditorWindow : EditorWindow
{
    // ─────────────────────────────────────────────
    // Window State
    // ─────────────────────────────────────────────

    private MarchingCubeGenerator _generator;
    private OceanDensityBlender _blender;
    private POISpawner _poiSpawner;
    private Biome_SO _biomeConfig;

    private Vector2 _scrollPos;
    private int _activeTab;
    private bool _showLayerHelp;

    private readonly string[] _tabs = { "Terrain Layers", "Points of Interest", "Global Settings", "Generate" };

    private OceanLayerType _layerTypeToAdd = OceanLayerType.Seabed;

    private Dictionary<int, bool> _layerFoldouts = new Dictionary<int, bool>();
    private Dictionary<int, bool> _poiFoldouts = new Dictionary<int, bool>();

    private GUIStyle _headerStyle;
    private GUIStyle _sectionStyle;
    private GUIStyle _warningStyle;
    private GUIStyle _tabStyle;
    private bool _stylesInitialised;

    // ─────────────────────────────────────────────
    // Window Lifecycle
    // ─────────────────────────────────────────────

    [MenuItem("Window/Ocean Biome Tool")]
    public static void OpenWindow()
    {
        var win = GetWindow<OceanBiomeEditorWindow>("🌊 Ocean Biome Tool");
        win.minSize = new Vector2(400, 600);
        win.Refresh();
    }

    private void OnEnable() => Refresh();
    private void OnFocus() => Refresh();
    private void OnSelectionChange() => Refresh();

    private void Refresh()
    {
        _generator = FindObjectOfType<MarchingCubeGenerator>();
        _blender = _generator != null ? _generator.GetComponent<OceanDensityBlender>() : null;
        _poiSpawner = _generator != null ? _generator.GetComponent<POISpawner>() : null;

        // Use the exposed property instead of reflection
        _biomeConfig = _generator != null ? _generator.BiomeConfig : null;

        Repaint();
    }

    // ─────────────────────────────────────────────
    // Main GUI
    // ─────────────────────────────────────────────

    private void OnGUI()
    {
        InitStyles();
        _scrollPos = EditorGUILayout.BeginScrollView(_scrollPos);

        DrawHeader();

        if (_generator == null)
        {
            DrawNoGeneratorWarning();
            EditorGUILayout.EndScrollView();
            return;
        }

        DrawTabs();

        EditorGUILayout.Space(6);
        switch (_activeTab)
        {
            case 0: DrawTerrainLayersTab(); break;
            case 1: DrawPOITab(); break;
            case 2: DrawGlobalSettingsTab(); break;
            case 3: DrawGenerateTab(); break;
        }

        EditorGUILayout.EndScrollView();
    }

    // ─────────────────────────────────────────────
    // Header
    // ─────────────────────────────────────────────

    private void DrawHeader()
    {
        EditorGUILayout.Space(8);

        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.FlexibleSpace();
            EditorGUILayout.LabelField("Ocean Biome Tool", _headerStyle);
            GUILayout.FlexibleSpace();
        }

        EditorGUILayout.Space(2);

        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField("Generator:", GUILayout.Width(70));
            var newGen = (MarchingCubeGenerator)EditorGUILayout.ObjectField(
                _generator, typeof(MarchingCubeGenerator), true);
            if (newGen != _generator)
            {
                _generator = newGen;
                Refresh();
            }
        }

        DrawDivider();
    }

    // ─────────────────────────────────────────────
    // Tabs
    // ─────────────────────────────────────────────

    private void DrawTabs()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            for (int i = 0; i < _tabs.Length; i++)
            {
                GUIStyle s = i == _activeTab ? _tabStyle : GUI.skin.button;
                if (GUILayout.Button(_tabs[i], s, GUILayout.Height(28)))
                    _activeTab = i;
            }
        }
    }

    // ─────────────────────────────────────────────
    // TAB: Terrain Layers
    // ─────────────────────────────────────────────

    private void DrawTerrainLayersTab()
    {
        if (_blender == null)
        {
            DrawWarningBox("No OceanDensityBlender found on the Generator object.");
            return;
        }

        var so = new SerializedObject(_blender);
        so.Update();

        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField("Terrain Layers", _sectionStyle);
            _showLayerHelp = GUILayout.Toggle(_showLayerHelp, "?", GUI.skin.button, GUILayout.Width(22));
        }

        if (_showLayerHelp)
        {
            EditorGUILayout.HelpBox(
                "Layers are blended top-to-bottom. Start with a Seabed layer (Add), " +
                "then add Cavern layers (Subtract) to carve into it. " +
                "Check the Console after generating for the density range log.",
                MessageType.Info);
        }

        var layersProp = so.FindProperty("terrainLayers");

        for (int i = 0; i < layersProp.arraySize; i++)
        {
            var layerRef = layersProp.GetArrayElementAtIndex(i).objectReferenceValue as OceanTerrainLayer_SO;
            DrawLayerCard(layerRef, i, layersProp);
        }

        EditorGUILayout.Space(8);

        using (new EditorGUILayout.VerticalScope(GUI.skin.box))
        {
            EditorGUILayout.LabelField("Add Layer", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                _layerTypeToAdd = (OceanLayerType)EditorGUILayout.EnumPopup(_layerTypeToAdd);
                if (GUILayout.Button("+ Add", GUILayout.Width(60)))
                    AddLayer(_layerTypeToAdd, layersProp, so);
            }
        }

        so.ApplyModifiedProperties();
    }

    private void DrawLayerCard(OceanTerrainLayer_SO layer, int index, SerializedProperty listProp)
    {
        if (layer == null) return;

        if (!_layerFoldouts.ContainsKey(index)) _layerFoldouts[index] = true;

        Color headerColor = GetLayerTypeColor(layer.layerType);
        Rect cardRect = EditorGUILayout.BeginVertical(GUI.skin.box);
        EditorGUI.DrawRect(new Rect(cardRect.x, cardRect.y, 4, cardRect.height), headerColor);

        using (new EditorGUILayout.HorizontalScope())
        {
            layer.enabled = EditorGUILayout.Toggle(layer.enabled, GUILayout.Width(16));

            _layerFoldouts[index] = EditorGUILayout.Foldout(
                _layerFoldouts[index],
                $"{GetLayerTypeIcon(layer.layerType)}  {layer.layerName}  [{layer.layerType}]",
                true);

            GUILayout.FlexibleSpace();
            EditorGUILayout.LabelField($"W: {layer.blendWeight:F2}", GUILayout.Width(55));

            GUI.enabled = index > 0;
            if (GUILayout.Button("▲", GUILayout.Width(22))) MoveLayer(listProp, index, -1);
            GUI.enabled = index < listProp.arraySize - 1;
            if (GUILayout.Button("▼", GUILayout.Width(22))) MoveLayer(listProp, index, 1);
            GUI.enabled = true;
            if (GUILayout.Button("✕", GUILayout.Width(22))) RemoveLayer(listProp, index);
        }

        if (_layerFoldouts[index])
        {
            EditorGUI.indentLevel++;
            var layerSO = new SerializedObject(layer);
            layerSO.Update();

            DrawPropertySection(layerSO, "Noise Profile", "noiseProfile");
            DrawPropertyRange(layerSO, "Blend Weight", "blendWeight");
            DrawPropertyRange(layerSO, "Base Depth", "baseDepth");
            DrawPropertyRange(layerSO, "Height Variance", "heightVariance");
            DrawPropertySection(layerSO, "Height Remap", "heightRemap");
            DrawPropertyRange(layerSO, "Smoothing", "smoothing");
            DrawPropertyRange(layerSO, "Edginess", "edginess");
            DrawPropertyRange(layerSO, "Overhang Strength", "overhangStrength");

            if (layer.overhangStrength > 0f)
            {
                EditorGUI.indentLevel++;
                DrawPropertyRange(layerSO, "Overhang Scale", "overhangScale");
                EditorGUI.indentLevel--;
            }

            // Seabed detail
            EditorGUILayout.PropertyField(layerSO.FindProperty("enableSeabedDetail"));
            if (layer.enableSeabedDetail)
            {
                EditorGUI.indentLevel++;
                DrawPropertyRange(layerSO, "Detail Amplitude", "detailAmplitude");
                DrawPropertyRange(layerSO, "Detail Frequency", "detailFrequency");
                EditorGUI.indentLevel--;
            }

            // Caverns
            if (layer.layerType == OceanLayerType.Cavern || layer.layerType == OceanLayerType.Tunnel
                || layer.enableCaverns)
            {
                EditorGUILayout.LabelField("Caverns", EditorStyles.boldLabel);
                EditorGUILayout.PropertyField(layerSO.FindProperty("enableCaverns"));
                if (layer.enableCaverns)
                {
                    EditorGUI.indentLevel++;
                    EditorGUILayout.PropertyField(layerSO.FindProperty("cavernNoiseProfile"));
                    DrawPropertyRange(layerSO, "Threshold", "cavernThreshold");
                    DrawPropertyRange(layerSO, "Size", "cavernSize");
                    DrawPropertyRange(layerSO, "Vertical Bias", "cavernVerticalBias");
                    EditorGUI.indentLevel--;
                }
            }

            // Abyss
            if (layer.layerType == OceanLayerType.Abyss || layer.enableAbyssalDrop)
            {
                EditorGUILayout.LabelField("Abyss", EditorStyles.boldLabel);
                EditorGUILayout.PropertyField(layerSO.FindProperty("enableAbyssalDrop"));
                if (layer.enableAbyssalDrop)
                {
                    EditorGUI.indentLevel++;
                    DrawPropertyRange(layerSO, "Depth", "abyssalDepth");
                    DrawPropertyRange(layerSO, "Radius", "abyssalRadius");
                    DrawPropertyRange(layerSO, "Falloff", "abyssalFalloff");
                    EditorGUILayout.PropertyField(layerSO.FindProperty("abyssalCenter"));
                    EditorGUI.indentLevel--;
                }
            }

            // Floor clamp
            EditorGUILayout.PropertyField(layerSO.FindProperty("enableFloorClamp"));
            if (layer.enableFloorClamp)
            {
                EditorGUI.indentLevel++;
                DrawPropertyRange(layerSO, "Floor Clamp Depth", "floorClampDepth");
                EditorGUI.indentLevel--;
            }

            // Depth mask
            EditorGUILayout.PropertyField(layerSO.FindProperty("enableDepthMask"));
            if (layer.enableDepthMask)
            {
                EditorGUI.indentLevel++;
                DrawPropertyRange(layerSO, "Depth Min", "depthMaskMin");
                DrawPropertyRange(layerSO, "Depth Max", "depthMaskMax");
                DrawPropertyRange(layerSO, "Mask Falloff", "depthMaskFalloff");
                EditorGUI.indentLevel--;
            }

            // Blend mode
            DrawPropertySection(layerSO, "Blend Mode", "blendMode");

            layerSO.ApplyModifiedProperties();
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.EndVertical();
        EditorGUILayout.Space(3);
    }

    // ─────────────────────────────────────────────
    // TAB: Points of Interest
    // ─────────────────────────────────────────────

    private void DrawPOITab()
    {
        if (_poiSpawner == null)
        {
            DrawWarningBox("No POISpawner found on the Generator object.");
            return;
        }

        EditorGUILayout.LabelField("Points of Interest", _sectionStyle);

        var so = new SerializedObject(_poiSpawner);
        so.Update();

        var poiListProp = so.FindProperty("poiDefinitions");

        for (int i = 0; i < poiListProp.arraySize; i++)
        {
            var poi = poiListProp.GetArrayElementAtIndex(i).objectReferenceValue as POIData_SO;
            DrawPOICard(poi, i, poiListProp);
        }

        EditorGUILayout.Space(8);

        using (new EditorGUILayout.VerticalScope(GUI.skin.box))
        {
            EditorGUILayout.LabelField("Add POI", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                var newPOI = (POIData_SO)EditorGUILayout.ObjectField(null, typeof(POIData_SO), false);
                if (newPOI != null)
                {
                    int idx = poiListProp.arraySize;
                    poiListProp.InsertArrayElementAtIndex(idx);
                    poiListProp.GetArrayElementAtIndex(idx).objectReferenceValue = newPOI;
                }
                if (GUILayout.Button("Create New POI Asset", GUILayout.Width(150)))
                    CreateNewPOIAsset(poiListProp);
            }
        }

        EditorGUILayout.Space(4);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Spawn All POIs")) _poiSpawner.SpawnAll();
            if (GUILayout.Button("Clear POIs")) _poiSpawner.ClearAll();
        }

        so.ApplyModifiedProperties();
    }

    private void DrawPOICard(POIData_SO poi, int index, SerializedProperty listProp)
    {
        if (poi == null) return;
        if (!_poiFoldouts.ContainsKey(index)) _poiFoldouts[index] = false;

        using (new EditorGUILayout.VerticalScope(GUI.skin.box))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                _poiFoldouts[index] = EditorGUILayout.Foldout(
                    _poiFoldouts[index],
                    $"{GetPOICategoryIcon(poi.category)}  {poi.poiName}  [{poi.category}]",
                    true);
                GUILayout.FlexibleSpace();

                if (poi.placementMode == POIPlacementMode.Manual)
                {
                    if (GUILayout.Button("Focus", GUILayout.Width(50)))
                        SceneView.lastActiveSceneView?.LookAt(poi.manualPosition);
                }
                if (GUILayout.Button("✕", GUILayout.Width(22)))
                {
                    var element = listProp.GetArrayElementAtIndex(index);
                    if (element.objectReferenceValue != null)
                    {
                        element.objectReferenceValue = null;
                    }
                    listProp.DeleteArrayElementAtIndex(index);
                    return;
                }
            }

            if (_poiFoldouts[index])
            {
                EditorGUI.indentLevel++;
                var poiSO = new SerializedObject(poi);
                poiSO.Update();
                EditorGUILayout.PropertyField(poiSO.FindProperty("poiName"));
                EditorGUILayout.PropertyField(poiSO.FindProperty("category"));
                EditorGUILayout.PropertyField(poiSO.FindProperty("placementMode"));
                if (poi.placementMode == POIPlacementMode.Manual)
                    EditorGUILayout.PropertyField(poiSO.FindProperty("manualPosition"));
                EditorGUILayout.PropertyField(poiSO.FindProperty("exclusionRadius"));
                EditorGUILayout.PropertyField(poiSO.FindProperty("flattenArea"));
                if (poi.flattenArea)
                {
                    EditorGUI.indentLevel++;
                    EditorGUILayout.PropertyField(poiSO.FindProperty("flattenRadius"));
                    EditorGUILayout.PropertyField(poiSO.FindProperty("flattenFalloff"));
                    EditorGUI.indentLevel--;
                }
                EditorGUILayout.PropertyField(poiSO.FindProperty("carveSpace"));
                if (poi.carveSpace)
                {
                    EditorGUI.indentLevel++;
                    EditorGUILayout.PropertyField(poiSO.FindProperty("carveRadius"));
                    EditorGUI.indentLevel--;
                }
                EditorGUILayout.PropertyField(poiSO.FindProperty("prefabOptions"), true);
                EditorGUILayout.PropertyField(poiSO.FindProperty("gameplayTags"), true);
                EditorGUILayout.PropertyField(poiSO.FindProperty("designerNotes"));
                poiSO.ApplyModifiedProperties();
                EditorGUI.indentLevel--;
            }
        }
        EditorGUILayout.Space(3);
    }

    // ─────────────────────────────────────────────
    // TAB: Global Settings
    // ─────────────────────────────────────────────

    private void DrawGlobalSettingsTab()
    {
        EditorGUILayout.LabelField("Global Settings", _sectionStyle);

        // ── Biome Config ──────────────────────────────────────────────────
        if (_biomeConfig != null)
        {
            EditorGUILayout.LabelField("Biome Config", EditorStyles.boldLabel);
            var bcSO = new SerializedObject(_biomeConfig);
            bcSO.Update();

            EditorGUILayout.PropertyField(bcSO.FindProperty("gridDimensions"));
            EditorGUILayout.PropertyField(bcSO.FindProperty("voxelScale"));
            EditorGUILayout.PropertyField(bcSO.FindProperty("worldScale"));
            EditorGUILayout.PropertyField(bcSO.FindProperty("chunkSize"));
            EditorGUILayout.PropertyField(bcSO.FindProperty("maxActiveChunks"));
            EditorGUILayout.Space(4);
            EditorGUILayout.PropertyField(bcSO.FindProperty("isoSurfaceThreshold"));
            EditorGUILayout.Space(4);
            EditorGUILayout.PropertyField(bcSO.FindProperty("useFlatShading"));
            EditorGUILayout.PropertyField(bcSO.FindProperty("baseMaterial"));
            EditorGUILayout.Space(4);
            EditorGUILayout.PropertyField(bcSO.FindProperty("generateColliders"));
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Atmosphere", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(bcSO.FindProperty("fogColor"));
            EditorGUILayout.PropertyField(bcSO.FindProperty("fogDensity"));
            EditorGUILayout.PropertyField(bcSO.FindProperty("causticsIntensity"));

            bcSO.ApplyModifiedProperties();
        }
        else
        {
            DrawWarningBox("No Biome_SO assigned on the MarchingCubeGenerator component.");
        }

        // ── Density Blender ───────────────────────────────────────────────
        if (_blender != null)
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Density Blender", EditorStyles.boldLabel);
            var bSO = new SerializedObject(_blender);
            bSO.Update();

            EditorGUILayout.PropertyField(bSO.FindProperty("globalDensityScale"));
            EditorGUILayout.PropertyField(bSO.FindProperty("verticalScale"));
            EditorGUILayout.PropertyField(bSO.FindProperty("globalHeightBias"));
            EditorGUILayout.Space(4);
            EditorGUILayout.PropertyField(bSO.FindProperty("enforceWaterColumn"));
            if (_blender.enforceWaterColumn)
            {
                EditorGUI.indentLevel++;
                EditorGUILayout.PropertyField(bSO.FindProperty("waterColumnDepth"));
                EditorGUILayout.PropertyField(bSO.FindProperty("waterColumnFalloff"));
                EditorGUI.indentLevel--;
            }
            EditorGUILayout.Space(4);
            EditorGUILayout.PropertyField(bSO.FindProperty("showDebugLogs"));

            bSO.ApplyModifiedProperties();
        }
    }

    // ─────────────────────────────────────────────
    // TAB: Generate
    // ─────────────────────────────────────────────

    private void DrawGenerateTab()
    {
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Generation", _sectionStyle);
        EditorGUILayout.Space(4);

        // Warn if Biome_SO is missing
        if (_biomeConfig == null)
        {
            DrawWarningBox("Assign a Biome_SO asset to the MarchingCubeGenerator before generating.");
            EditorGUILayout.Space(4);
        }

        // Warn if no layers
        if (_blender != null && _blender.terrainLayers.Count == 0)
        {
            DrawWarningBox("No terrain layers added. Go to the Terrain Layers tab and add at least one.");
            EditorGUILayout.Space(4);
        }

        // Generate button — calls the full pipeline
        GUI.enabled = _biomeConfig != null;
        if (GUILayout.Button("Generate Biome", GUILayout.Height(44)))
        {
            Undo.RecordObject(_generator.gameObject, "Generate Ocean Biome");
            _generator.Generate();
            EditorUtility.SetDirty(_generator);
            UnityEditor.SceneManagement.EditorSceneManager
                .MarkSceneDirty(_generator.gameObject.scene);
            Refresh();
        }
        GUI.enabled = true;

        EditorGUILayout.Space(4);

        // Clear button
        if (GUILayout.Button("Clear", GUILayout.Height(28)))
        {
            _generator.Clear();
            EditorUtility.SetDirty(_generator);
            UnityEditor.SceneManagement.EditorSceneManager
                .MarkSceneDirty(_generator.gameObject.scene);
        }

        EditorGUILayout.Space(12);

        // Preset save
        if (_biomeConfig != null)
        {
            EditorGUILayout.LabelField("Presets", EditorStyles.boldLabel);
            if (GUILayout.Button("Save Current Settings as Preset"))
                SavePreset();
        }

        // Tip
        EditorGUILayout.Space(8);
        EditorGUILayout.HelpBox(
            "After generating, check the Console for the density range log.\n" +
            "If it says 'WARNING — threshold outside range', adjust Global Height Bias " +
            "in the Global Settings tab until the range straddles the Iso Surface Threshold.",
            MessageType.Info);
    }

    // ─────────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────────

    private void AddLayer(OceanLayerType type, SerializedProperty listProp, SerializedObject blenderSO)
    {
        string path = EditorUtility.SaveFilePanelInProject(
            "Save Terrain Layer", $"Layer_{type}", "asset",
            "Choose where to save the new terrain layer asset");
        if (string.IsNullOrEmpty(path)) return;

        var layer = ScriptableObject.CreateInstance<OceanTerrainLayer_SO>();
        layer.layerType = type;
        layer.ApplyLayerTypeDefaults();
        AssetDatabase.CreateAsset(layer, path);
        AssetDatabase.SaveAssets();

        int idx = listProp.arraySize;
        listProp.InsertArrayElementAtIndex(idx);
        listProp.GetArrayElementAtIndex(idx).objectReferenceValue = layer;
        blenderSO.ApplyModifiedProperties();
    }

    private void MoveLayer(SerializedProperty listProp, int index, int dir) =>
        listProp.MoveArrayElement(index, index + dir);

    private void RemoveLayer(SerializedProperty listProp, int index)
    {
        var element = listProp.GetArrayElementAtIndex(index);
        if (element.objectReferenceValue != null)
        {
            element.objectReferenceValue = null;
        }
        listProp.DeleteArrayElementAtIndex(index);
    }

    private void CreateNewPOIAsset(SerializedProperty listProp)
    {
        string path = EditorUtility.SaveFilePanelInProject(
            "Save POI", "NewPOI", "asset", "Choose where to save the POI asset");
        if (string.IsNullOrEmpty(path)) return;

        var poi = ScriptableObject.CreateInstance<POIData_SO>();
        AssetDatabase.CreateAsset(poi, path);
        AssetDatabase.SaveAssets();

        int idx = listProp.arraySize;
        listProp.InsertArrayElementAtIndex(idx);
        listProp.GetArrayElementAtIndex(idx).objectReferenceValue = poi;
    }

    private void SavePreset()
    {
        string path = EditorUtility.SaveFilePanelInProject(
            "Save Preset", "BiomePreset", "asset", "Choose preset save location");
        if (string.IsNullOrEmpty(path)) return;

        var preset = ScriptableObject.CreateInstance<Biome_SO>();
        EditorUtility.CopySerialized(_biomeConfig, preset);
        AssetDatabase.CreateAsset(preset, path);
        AssetDatabase.SaveAssets();
        Debug.Log($"[OceanBiomeTool] Preset saved to {path}");
    }

    private void DrawNoGeneratorWarning()
    {
        EditorGUILayout.Space(20);
        DrawWarningBox("No MarchingCubeGenerator found in the scene.\nAdd one to a GameObject to get started.");
        if (GUILayout.Button("Create Generator Object"))
        {
            var go = new GameObject("Ocean Biome Generator");
            go.AddComponent<MarchingCubeGenerator>();
            go.AddComponent<OceanDensityBlender>();
            go.AddComponent<POISpawner>();
            Selection.activeGameObject = go;
            Undo.RegisterCreatedObjectUndo(go, "Create Ocean Biome Generator");
            Refresh();
        }
    }

    private void DrawWarningBox(string msg) =>
        EditorGUILayout.HelpBox(msg, MessageType.Warning);

    private void DrawDivider()
    {
        EditorGUILayout.Space(2);
        Rect r = EditorGUILayout.GetControlRect(false, 1);
        EditorGUI.DrawRect(r, new Color(0.5f, 0.5f, 0.5f, 0.3f));
        EditorGUILayout.Space(2);
    }

    private void DrawPropertySection(SerializedObject so, string label, string propName)
    {
        var prop = so.FindProperty(propName);
        if (prop != null) EditorGUILayout.PropertyField(prop, new GUIContent(label));
    }

    private void DrawPropertyRange(SerializedObject so, string label, string propName)
    {
        var prop = so.FindProperty(propName);
        if (prop != null) EditorGUILayout.PropertyField(prop, new GUIContent(label));
    }

    // ─────────────────────────────────────────────
    // Styling
    // ─────────────────────────────────────────────

    private void InitStyles()
    {
        if (_stylesInitialised) return;

        _headerStyle = new GUIStyle(EditorStyles.boldLabel)
        {
            fontSize = 16,
            alignment = TextAnchor.MiddleCenter
        };

        _sectionStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 13 };
        _warningStyle = new GUIStyle(EditorStyles.helpBox);

        _tabStyle = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold };
        _tabStyle.normal.textColor = Color.white;
        _tabStyle.normal.background = MakeTex(2, 2, new Color(0.2f, 0.5f, 0.7f));

        _stylesInitialised = true;
    }

    private static Texture2D MakeTex(int w, int h, Color col)
    {
        var pix = new Color[w * h];
        for (int i = 0; i < pix.Length; i++) pix[i] = col;
        var t = new Texture2D(w, h);
        t.SetPixels(pix);
        t.Apply();
        return t;
    }

    // ─────────────────────────────────────────────
    // Icons / Colors
    // ─────────────────────────────────────────────

    private static string GetLayerTypeIcon(OceanLayerType t) => t switch
    {
        OceanLayerType.Seabed => "〰",
        OceanLayerType.RockyReef => "🪨",
        OceanLayerType.Cavern => "🕳",
        OceanLayerType.Tunnel => "〇",
        OceanLayerType.Abyss => "▼",
        OceanLayerType.HydrothermalVent => "♨",
        OceanLayerType.CoralFormation => "🌿",
        _ => "◆"
    };

    private static string GetPOICategoryIcon(POICategory c) => c switch
    {
        POICategory.Treasure => "💎",
        POICategory.EventTrigger => "⚡",
        POICategory.EnemySpawn => "⚔",
        POICategory.Shrine => "✦",
        POICategory.Shipwreck => "⛵",
        POICategory.HydrothermalVent => "♨",
        POICategory.CoralGarden => "🌿",
        POICategory.Landmark => "📍",
        POICategory.SecretPassage => "🔑",
        _ => "◆"
    };

    private static Color GetLayerTypeColor(OceanLayerType t) => t switch
    {
        OceanLayerType.Seabed => new Color(0.6f, 0.8f, 0.4f),
        OceanLayerType.RockyReef => new Color(0.7f, 0.6f, 0.4f),
        OceanLayerType.Cavern => new Color(0.5f, 0.3f, 0.7f),
        OceanLayerType.Tunnel => new Color(0.4f, 0.3f, 0.8f),
        OceanLayerType.Abyss => new Color(0.1f, 0.2f, 0.6f),
        OceanLayerType.HydrothermalVent => new Color(0.9f, 0.4f, 0.2f),
        OceanLayerType.CoralFormation => new Color(0.9f, 0.6f, 0.7f),
        _ => Color.gray
    };
}
#endif