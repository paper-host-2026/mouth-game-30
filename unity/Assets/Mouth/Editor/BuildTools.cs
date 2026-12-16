using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// バッチモードで呼ぶ：材質と場面を作り、WebGL に書き出す
public static class BuildTools
{
    const string MAT = "Assets/Mouth/Materials";

    static Material Lit(string name, Color c, float smooth, Color? emit = null)
    {
        string path = MAT + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.shader = Shader.Find("Universal Render Pipeline/Lit");
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
        if (emit.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emit.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
        else m.DisableKeyword("_EMISSION");
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }
    static Material Unlit(string name, Color c)
    {
        string path = MAT + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(m, path); }
        m.shader = Shader.Find("Universal Render Pipeline/Unlit"); m.SetColor("_BaseColor", c);
        EditorUtility.SetDirty(m);
        return m;
    }

    [MenuItem("Mouth/Setup Scene")]
    public static void Setup()
    {
        Directory.CreateDirectory(MAT);
        var sceneDir = "Assets/Mouth/Scenes"; Directory.CreateDirectory(sceneDir);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("Game");
        var g = go.AddComponent<Game>();
        g.enamel = Lit("Enamel", new Color(0.96f, 0.94f, 0.88f), 0.82f);
        g.gum = Lit("Gum", new Color(0.93f, 0.46f, 0.53f), 0.62f);
        g.mouth = Lit("Mouth", new Color(0.40f, 0.07f, 0.11f), 0.45f);
        g.tongue = Lit("Tongue", new Color(0.86f, 0.36f, 0.42f), 0.55f);
        g.lip = Lit("Lip", new Color(0.80f, 0.36f, 0.40f), 0.5f);
        g.tartarMat = Lit("Tartar", new Color(0.80f, 0.68f, 0.38f), 0.18f);
        g.germMat = Lit("Germ", new Color(0.30f, 0.80f, 0.40f), 0.6f);
        g.germPowerMat = Lit("GermPower", new Color(0.60f, 0.36f, 0.92f), 0.6f);
        g.eyeWhite = Lit("EyeWhite", Color.white, 0.7f);
        g.eyeBlack = Lit("EyeBlack", new Color(0.04f, 0.03f, 0.04f), 0.9f);
        g.bubbleMat = Lit("Bubble", new Color(0.92f, 0.97f, 1f), 0.95f, new Color(0.25f, 0.3f, 0.35f));
        g.sugarMat = Lit("Sugar", Color.white, 0.3f, new Color(0.3f, 0.3f, 0.3f));
        g.starMat = Lit("Star", new Color(1f, 0.85f, 0.25f), 0.6f, new Color(1.2f, 0.9f, 0.2f));
        g.bossMat = Lit("Boss", new Color(0.78f, 0.74f, 0.36f), 0.35f);
        g.cursorMat = Unlit("Cursor", Color.white);
        g.labelMat = Unlit("Label", Color.white);
        AssetDatabase.SaveAssets();
        string sp = sceneDir + "/Main.unity";
        EditorSceneManager.SaveScene(scene, sp);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(sp, true) };
    }

    public static void BuildWebGL()
    {
        Setup();
        PlayerSettings.runInBackground = true;
        PlayerSettings.WebGL.template = "PROJECT:Mouth";
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        PlayerSettings.productName = "Mutans";
        string outDir = Path.GetFullPath("Build/WebGL");
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { "Assets/Mouth/Scenes/Main.unity" }, locationPathName = outDir, target = BuildTarget.WebGL, options = BuildOptions.None });
        Debug.Log("BUILD RESULT: " + r.summary.result + " errors=" + r.summary.totalErrors + " size=" + r.summary.totalSize);
        if (r.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
    }
}
