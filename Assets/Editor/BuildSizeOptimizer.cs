using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 抖音小游戏包体瘦身工具
/// 菜单：Tools/包体优化/*
/// 目标：本地代码（主包 + wasmcode + data-package）控制在 30MB 以内
/// </summary>
public static class BuildSizeOptimizer
{
    const string SETTING_ASSET = "Assets/Editor/StarkBuilderSetting.asset";
    const string ART_ROOT = "Assets/The Archer";
    const int TEX_CAP = 1024;          // 贴图最长边上限
    const float SFX_QUALITY = 0.45f;   // 音效 Vorbis 质量

    [MenuItem("Tools/包体优化/1. 应用构建设置（剥离代码 + 关符号表）", false, 1)]
    public static void ApplyBuildSettings()
    {
        // ---- PlayerSettings ----
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.WebGL, ManagedStrippingLevel.High);
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.debugSymbolMode = (WebGLDebugSymbolMode)0; // Off，不生成 webgl.symbols.json(约8MB)
        PlayerSettings.WebGL.dataCaching = true;

        // ---- TTSDK 构建配置 ----
        var objs = AssetDatabase.LoadAllAssetsAtPath(SETTING_ASSET);
        if (objs != null && objs.Length > 0)
        {
            // 关键：输出根目录必须指回项目根，包目录才是 项目根/tt-minigame
            // 否则会在包目录里再套一个 tt-minigame + 一份原始 webgl/（多出 100MB+）
            string projectRoot = Directory.GetParent(Application.dataPath).FullName.Replace('/', '\\');
            string pkgPath = Path.Combine(projectRoot, "tt-minigame");

            var so = new SerializedObject(objs[0]);
            SetString(so, "OutputDir", projectRoot);
            SetString(so, "_webglPackagePath", pkgPath);
            SetInt(so, "symbolMode", 0);       // 不导出符号表（省 7MB）
            SetInt(so, "stripEngineCode", 1);
            SetInt(so, "needCompress", 1);     // Brotli
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(objs[0]);
            AssetDatabase.SaveAssets();
            Debug.Log($"[包体优化] 输出根目录：{projectRoot}\n               包目录：{pkgPath}");
        }
        else
        {
            Debug.LogWarning("[包体优化] 未找到 " + SETTING_ASSET + "，请手动在 TTSDK 面板关闭“导出符号表”");
        }

        Debug.Log("[包体优化] 已开启：High 代码剥离 / 引擎代码剥离 / Brotli / 关闭符号表。请重新构建验证。");
    }

    static void SetInt(SerializedObject so, string prop, int val)
    {
        var p = so.FindProperty(prop);
        if (p != null && p.propertyType == SerializedPropertyType.Integer) p.intValue = val;
    }

    static void SetString(SerializedObject so, string prop, string val)
    {
        var p = so.FindProperty(prop);
        if (p != null && p.propertyType == SerializedPropertyType.String) p.stringValue = val;
    }

    [MenuItem("Tools/包体优化/2. 输出包体占用报告", false, 2)]
    public static void Report()
    {
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (scenes.Length == 0) { Debug.LogError("[包体优化] 构建场景列表为空"); return; }

        var deps = AssetDatabase.GetDependencies(scenes, true);
        var rows = new List<(string path, string type, double mb, string note)>();

        foreach (var p in deps)
        {
            if (AssetDatabase.IsValidFolder(p)) continue;
            var t = AssetDatabase.GetMainAssetTypeAtPath(p);
            if (t == null) continue;
            double mb = 0; string note = "";
            try
            {
                if (t == typeof(Texture2D))
                {
                    var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                    var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                    if (tex == null) continue;
                    int w = Mathf.Min(tex.width, ti != null ? ti.maxTextureSize : 2048);
                    int h = Mathf.Min(tex.height, ti != null ? ti.maxTextureSize : 2048);
                    double bpp = (ti != null && ti.DoesSourceTextureHaveAlpha()) ? 1.0 : 0.5; // DXT5 / DXT1
                    mb = w * (double)h * bpp * 4.0 / 3.0 / 1048576.0;
                    note = $"{tex.width}x{tex.height} max={ti?.maxTextureSize}";
                }
                else if (t == typeof(AudioClip))
                {
                    var ai = AssetImporter.GetAtPath(p) as AudioImporter;
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(p);
                    if (clip == null) continue;
                    double sec = clip.samples / (double)Mathf.Max(1, clip.frequency);
                    mb = sec * 65000.0 / 8.0 / 1048576.0; // Vorbis 约 65kbps
                    note = $"{sec:F1}s q={ai?.defaultSampleSettings.quality}";
                }
                else if (t == typeof(Mesh))
                {
                    var m = AssetDatabase.LoadAssetAtPath<Mesh>(p);
                    if (m == null) continue;
                    mb = m.vertexCount * 32.0 / 1048576.0;
                    note = $"verts={m.vertexCount}";
                }
                else continue;
            }
            catch { continue; }
            rows.Add((p, t.Name, mb, note));
        }

        rows.Sort((a, b) => b.mb.CompareTo(a.mb));
        var sb = new StringBuilder();
        sb.AppendLine("# 包体占用估算（仅构建场景依赖的贴图/音频/网格）");
        foreach (var g in rows.GroupBy(r => r.type))
            sb.AppendLine($"# {g.Key}: {g.Sum(x => x.mb):F2} MB / {g.Count()} 个");
        sb.AppendLine();
        foreach (var r in rows.Take(40))
            sb.AppendLine($"{r.mb,7:F2} MB  [{r.type}] {r.path}  ({r.note})");

        var outPath = Path.Combine(Directory.GetCurrentDirectory(), "BuildSizeReport.txt");
        File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
        Debug.Log(sb.ToString());
        EditorUtility.RevealInFinder(outPath);
    }

    [MenuItem("Tools/包体优化/3. 贴图批量降档（最长边 1024）", false, 3)]
    public static void DownscaleTextures()
    {
        var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { ART_ROOT });
        int changed = 0;
        try
        {
            for (int i = 0; i < guids.Length; i++)
            {
                var p = AssetDatabase.GUIDToAssetPath(guids[i]);
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti == null) continue;
                bool dirty = false;
                if (ti.maxTextureSize > TEX_CAP) { ti.maxTextureSize = TEX_CAP; dirty = true; }
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ)
                { ti.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
                if (!dirty) continue;
                EditorUtility.DisplayProgressBar("贴图降档", p, i / (float)guids.Length);
                ti.SaveAndReimport();
                changed++;
            }
        }
        finally { EditorUtility.ClearProgressBar(); }
        Debug.Log($"[包体优化] 已调整 {changed} 张贴图（maxSize<={TEX_CAP}）。");
    }

    [MenuItem("Tools/包体优化/4. 音效再压缩（q0.45 / 16kHz，不含音乐）", false, 4)]
    public static void CompressAudio()
    {
        var guids = AssetDatabase.FindAssets("t:AudioClip", new[] { ART_ROOT });
        int changed = 0;
        try
        {
            for (int i = 0; i < guids.Length; i++)
            {
                var p = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (p.Replace('\\', '/').Contains("/Audio/Music/")) continue; // 音乐已压到 0.4，且 22kHz 保听感
                var ai = AssetImporter.GetAtPath(p) as AudioImporter;
                if (ai == null) continue;
                var s = ai.defaultSampleSettings;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality = SFX_QUALITY;
                s.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
                s.sampleRateOverride = 16000;
                s.loadType = AudioClipLoadType.DecompressOnLoad;
                ai.defaultSampleSettings = s;
                ai.forceToMono = true;
                EditorUtility.DisplayProgressBar("音效压缩", p, i / (float)guids.Length);
                ai.SaveAndReimport();
                changed++;
            }
        }
        finally { EditorUtility.ClearProgressBar(); }
        Debug.Log($"[包体优化] 已压缩 {changed} 个音效（Vorbis q{SFX_QUALITY} / 16kHz / 单声道）。");
    }

    // ------------------------------------------------------------------
    // 5. 定向瘦身：只动实际进入包体、且明显超规格的那十几张贴图
    //    依据：UnityPy 解析构建产物，贴图占序列化数据 98MB/114MB
    // ------------------------------------------------------------------
    [MenuItem("Tools/包体优化/5. 定向瘦身关键大贴图（预估 -31MB）", false, 5)]
    public static void TrimBigTextures()
    {
        var rules = new TexRule[]
        {
            // 2048 环境图集 -> 1024（6 张，共 16MB -> 4MB）
            new TexRule("Assets/The Archer/Textures/Environments/env_temple_atlas.png", 1024, true),
            new TexRule("Assets/The Archer/Textures/Environments/env_temple_grass_1.png", 1024, true),
            new TexRule("Assets/The Archer/Textures/Environments/env_temple_grass_2.png", 1024, true),
            new TexRule("Assets/The Archer/Textures/Environments/env_chamber_atlas.png", 1024, true),
            new TexRule("Assets/The Archer/Textures/Environments/env_chamber_atlas_frozen.png", 1024, true),
            new TexRule("Assets/The Archer/Textures/Environments/env_chamber_icicle_texture.png", 1024, true),
            // 主角贴图 2048 -> 1024（5.3MB -> 1.3MB）
            new TexRule("Assets/The Archer/Textures/Heroes/hero_archer_texture.png", 1024, true),
            // 竖版背景 1024x2048 -> 512
            new TexRule("Assets/The Archer/Textures/Environments/env_temple_background.png", 512, true),
            new TexRule("Assets/The Archer/Textures/Environments/env_chamber_background.png", 512, true),
            new TexRule("Assets/The Archer/Textures/Environments/env_chamber_background_frozen.png", 512, true),
            new TexRule("Assets/The Archer/Textures/Environments/water_2_texture.png", 512, true),
            new TexRule("Assets/The Archer/Textures/Environments/clouds_texture.png", 512, true),
            // 2048 的 UI 圆形图标 -> 512 且不要 mipmap（4MB -> 0.25MB）
            new TexRule("Assets/The Archer/Sprites/UI/Generic/ui_symbol_round.png", 512, false),
            // 未压缩格式（ARGB32/ARGB4444）转 DXT5
            new TexRule("Assets/AdSDK/AdSDK/Resources/侧边栏底板.png", 512, false),
            new TexRule("Assets/The Archer/Sprites/VFX/vfx_ring_dissolve_3x2.png", 512, false),
            new TexRule("Assets/The Archer/Sprites/UI/Game/Ability Selector/ui_card_back.png", 512, false),
            new TexRule("Assets/The Archer/Sprites/UI/Game/Ability Selector/ui_card_back_moving.png", 512, false),
            new TexRule("Assets/The Archer/Sprites/UI/Main Menu/ui_background_blue.png", 512, false),
            new TexRule("Assets/The Archer/Sprites/UI/Game/Ability Selector/ui_background_gradient.png", 512, false),
        };

        int ok = 0, miss = 0;
        try
        {
            for (int i = 0; i < rules.Length; i++)
            {
                var r = rules[i];
                var ti = AssetImporter.GetAtPath(r.path) as TextureImporter;
                if (ti == null)
                {
                    Debug.LogWarning("[包体优化] 找不到贴图：" + r.path);
                    miss++;
                    continue;
                }
                EditorUtility.DisplayProgressBar("定向瘦身", r.path, i / (float)rules.Length);
                ti.maxTextureSize = r.max;
                ti.mipmapEnabled = r.mip;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.isReadable = false;
                ti.SaveAndReimport();
                ok++;
            }
        }
        finally { EditorUtility.ClearProgressBar(); }

        Debug.Log($"[包体优化] 定向瘦身完成：处理 {ok} 张，缺失 {miss} 张。序列化数据预估减少约 31MB，data-package 预计从 25.9MB 降到 18~20MB。");
    }

    // ------------------------------------------------------------------
    // 6. 可选：剩余大贴图启用 Crunch（只减包体，不减显存，代价是首次加载变慢）
    // ------------------------------------------------------------------
    [MenuItem("Tools/包体优化/6. 剩余大贴图启用 Crunch（可选）", false, 6)]
    public static void CrunchRemaining()
    {
        var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { ART_ROOT });
        int changed = 0;
        try
        {
            for (int i = 0; i < guids.Length; i++)
            {
                var p = AssetDatabase.GUIDToAssetPath(guids[i]);
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti == null) continue;
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                if (tex == null) continue;
                int m = Mathf.Max(tex.width, tex.height);
                if (m <= 256) continue;                    // 小图不值得
                if (ti.crunchedCompression) continue;
                EditorUtility.DisplayProgressBar("Crunch", p, i / (float)guids.Length);
                ti.crunchedCompression = true;
                ti.compressionQuality = 50;
                ti.SaveAndReimport();
                changed++;
            }
        }
        finally { EditorUtility.ClearProgressBar(); }
        Debug.Log($"[包体优化] 已对 {changed} 张中大型贴图启用 Crunch，重新构建后对比 data-package 大小。");
    }

    class TexRule
    {
        public string path;
        public int max;
        public bool mip;
        public TexRule(string p, int m, bool mm) { path = p; max = m; mip = mm; }
    }
}
