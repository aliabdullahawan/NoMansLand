using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// "Tools > NoMansLand > Env > Prepare Env Assets": gets the environment packs ready for the game and fills
// Resources/EnvCatalog (what Ambience, Weather, Footsteps and the grenades pick from at random):
//  * FMOD plugin import settings re-saved for this Unity, more FMOD voices;
//  * pink materials fixed (grenade pack + wood logs: Built-in Standard / missing shader -> URP Lit);
//  * the long background recordings cut into seamless mono loops (2 min max; a 190 MB night recording becomes
//    a few MB) with even loudness; footsteps / one-shots set to decompress on load (FMOD reads them from memory);
//  * a smoke hiss and a flash-bang crack synthesised (no such clips in the packs);
//  * URP-ready rain (RainMaker + Rainy VFX), snow, lightning bolt material, grenade smoke material;
//  * cleaned copies of the fire / explosion / smoke / splash effects (no missing scripts, no own audio);
//  * grenade models (3 frags, flash, stun, smoke can, a molotov bottle made here) and water materials.
public static class EnvPrep
{
    const string Store = "Assets/ThirdParty/AssetsFromStore";
    const string Sites = "Assets/ThirdParty/AssetsFromThirdpartySites/Audio";
    const string Bg = Sites + "/BackGroundSounds";
    public const string Other = Sites + "/OtherAudioSamples";
    const string JDS = Sites + "/Footstep Foley SFX Pack JDSherbert/Stereo/wav (HD)/JDSherbert - Footstep Foley SFX Pack - Footstep (";
    const string CFS = Store + "/Classic Footstep SFX";
    const string SG = Store + "/The_Sound_Guild_FREE_PACK_Footsteps_Volume_02/WAV - 44100 Hz - 16 Bit";
    const string PP = Store + "/UnityTechnologies/ParticlePack/EffectExamples";
    const string VF = Store + "/Vefects/Free Fire VFX URP/Particles";
    const string Nades = Store + "/RealisticGrenadesPack";
    public const string OutAudio = "Assets/_Project/Audio/Ambience";
    public const string OutGen = "Assets/_Project/Audio/Generated";
    public const string OutSteps = OutGen + "/Steps";
    public const string OutFx = "Assets/_Project/Prefabs/Env";
    public const string OutMat = "Assets/_Project/Materials/Env";
    public const string CatPath = "Assets/_Project/Resources/EnvCatalog.asset";

    static readonly List<string> Log = new List<string>();

    [MenuItem("Tools/NoMansLand/Env/Prepare Env Assets")]
    public static void Prepare() => Run(false);

    [MenuItem("Tools/NoMansLand/Env/Prepare Env Assets (remake loops)")]
    public static void PrepareForce() => Run(true);

    static void Run(bool force)
    {
        Log.Clear();
        foreach (var d in new[] { OutAudio, OutGen, OutFx, OutMat, "Assets/_Project/Resources" }) Directory.CreateDirectory(d);
        try
        {
            FixFmod();
            FixMaterials();
            var cat = Catalog();
            Audio(cat, force);
            Effects(cat);
            Grenades(cat);
            Water();
            EditorUtility.SetDirty(cat);
            AssetDatabase.SaveAssets();
            Debug.Log("[EnvPrep] done\n" + string.Join("\n", Log));
        }
        catch (Exception e)
        {
            Debug.LogError("[EnvPrep] failed: " + e);
        }
    }

    // only the molotov bottle (FX_Molotov.prefab), without the rest of Prepare Env Assets
    [MenuItem("Tools/NoMansLand/Env/Rebuild Molotov Prefab")]
    public static void RebuildMolotov()
    {
        var cat = Catalog();
        cat.molotovModel = Molotov();
        EditorUtility.SetDirty(cat);
        AssetDatabase.SaveAssets();
        var flame = cat.molotovModel != null ? cat.molotovModel.transform.Find("Flame") : null;
        Debug.Log($"[EnvPrep] molotov rebuilt: {(cat.molotovModel != null ? AssetDatabase.GetAssetPath(cat.molotovModel) : "FAILED")}, rag flame {(flame != null && flame.GetComponent<RagFlame>() != null)}");
    }

    static EnvCatalog Catalog()
    {
        var cat = AssetDatabase.LoadAssetAtPath<EnvCatalog>(CatPath);
        if (cat == null) { cat = ScriptableObject.CreateInstance<EnvCatalog>(); AssetDatabase.CreateAsset(cat, CatPath); }
        return cat;
    }

    // ================================================================== FMOD
    static void FixFmod()
    {
        // old-format plugin import settings ("PluginImporter at version 1 ... re-save the file") -> saved again in this Unity's format
        var plugins = AssetDatabase.FindAssets("", new[] { "Assets/Plugins/FMOD" })
            .Select(AssetDatabase.GUIDToAssetPath).Distinct()
            .Where(p => AssetImporter.GetAtPath(p) is PluginImporter).ToList();
        if (plugins.Count > 0) AssetDatabase.ForceReserializeAssets(plugins, ForceReserializeAssetsOptions.ReserializeMetadata);
        Log.Add("FMOD plugin settings re-saved: " + plugins.Count);
        // more voices than the default 32: ambience beds + rain + a firefight at once
        var settings = FMODUnity.Settings.Instance;
        if (settings != null && settings.DefaultPlatform != null)
        {
            var so = new SerializedObject(settings.DefaultPlatform);
            SetInt(so, "Properties.RealChannelCount", 96);
            SetInt(so, "Properties.VirtualChannelCount", 512);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings.DefaultPlatform);
            EditorUtility.SetDirty(settings);
        }
    }

    static void SetInt(SerializedObject so, string path, int v)
    {
        var p = so.FindProperty(path);
        if (p == null) { Log.Add("FMOD setting not found: " + path); return; }
        p.FindPropertyRelative("Value").intValue = v;
        p.FindPropertyRelative("HasValue").boolValue = true;
    }

    // ================================================================== pink materials
    static void FixMaterials()
    {
        int n = ArmoryMat.ConvertStandard(new[] { Nades, Store + "/AwesomeFreeScans" });
        // the wood logs were made for a newer URP: their textures sit under the URP names
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        int w = 0;
        foreach (var g in AssetDatabase.FindAssets("t:Material", new[] { Store + "/AwesomeFreeScans" }))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g));
            if (m == null || m.shader != lit) continue;
            var so = new SerializedObject(m);
            var baseMap = Tex(so, "_BaseMap") ?? Tex(so, "_MainTex");
            if (m.GetTexture("_BaseMap") == null && baseMap != null) { m.SetTexture("_BaseMap", baseMap); w++; }
            var nrm = Tex(so, "_BumpMap");
            if (nrm != null && m.GetTexture("_BumpMap") == null) { m.SetTexture("_BumpMap", nrm); m.EnableKeyword("_NORMALMAP"); }
            m.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(m);
        }
        Log.Add("materials converted to URP: " + n + " (wood logs re-linked " + w + ")");
    }

    static Texture Tex(SerializedObject so, string name)
    {
        var a = so.FindProperty("m_SavedProperties.m_TexEnvs");
        if (a == null) return null;
        for (int i = 0; i < a.arraySize; i++)
        {
            var e = a.GetArrayElementAtIndex(i);
            if (e.FindPropertyRelative("first").stringValue == name)
                return e.FindPropertyRelative("second.m_Texture").objectReferenceValue as Texture;
        }
        return null;
    }

    // ================================================================== audio
    struct LoopSpec { public string cat, src, name; public float seconds; public bool seamless; }

    static LoopSpec L(string cat, string src, string name, float seconds = 120f, bool seamless = false) =>
        new LoopSpec { cat = cat, src = src, name = name, seconds = seconds, seamless = seamless };

    static readonly LoopSpec[] Loops =
    {
        L("dawn", Bg + "/freesound_community-sounds-at-dawn-21st-april-2012-18689.wav", "dawn_birds"),
        L("dawn", Bg + "/subhamita-early-morning-sound-in-village-345750.wav", "dawn_village"),
        L("day", Bg + "/farshad_hamzavi-spring-noon-coniferous-forest-wind-common-421016.wav", "day_forest_wind"),
        L("day", Bg + "/dragon-studio-wind-rustling-grass-339094.wav", "day_grass"),
        L("dusk", Bg + "/simous00-crickets-cicadas-3-529726.wav", "dusk_cicadas"),
        L("night", Bg + "/freesound_community-city-night-crickets-24013.wav", "night_crickets"),
        L("night", Bg + "/itisandiamit-deep_south-night-sounds-115466.wav", "night_forest"),
        L("night", Bg + "/simous00-crickets-cicadas-3-529726.wav", "dusk_cicadas"),
        L("wind", Bg + "/soundreality-wind-blowing-457954.wav", "wind_blowing"),
        L("wind", Store + "/RainMaker/Prefab/wind_normal1.ogg", "wind_normal"),
        L("cold", Bg + "/dragon-studio-winter-wind-402331.wav", "cold_winter_wind"),
        L("cold", Bg + "/shut_up_ghost-smooth-cold-wind-looped-135538.wav", "cold_smooth_wind"),
        L("storm", Bg + "/eryliaa-cold-strong-wind-sound-effect-336741.wav", "storm_strong_wind"),
        L("storm", Bg + "/shut_up_ghost-smooth-cold-wind-looped-135538.wav", "cold_smooth_wind"),
        L("rain", Bg + "/kalsstockmedia-crystal-clear-rain-sound-remastered-233354.wav", "rain_clear"),
        L("rain", Store + "/RainMaker/Prefab/rain_heavy.ogg", "rain_heavy"),
        L("rain", Store + "/RainMaker/Prefab/rain_medium.ogg", "rain_medium"),
        L("ocean", Bg + "/soundreality-baltic-sea-waves-beach-sound-619474.wav", "ocean_beach"),
        L("ocean", Bg + "/soundreality-waves-sfx-525010.wav", "ocean_waves"),
        L("ocean", Bg + "/dragon-studio-ocean-waves-376898.wav", "ocean_swell"),
        L("river", Bg + "/nils_vega-river-sounds-547976.wav", "river"),
        L("fire", Bg + "/soundreality-fire-ambience-528618.wav", "fire_crackle", 90f),
        L("fire", Bg + "/soundreality-fire-sound-334130.wav", "fire_burning"),
        L("fire", Store + "/Vefects/Free Fire VFX URP/Audio/SFX_FireBig_L.wav", "fire_big", 120f, true),
        L("fire", Store + "/Vefects/Free Fire VFX URP/Audio/SFX_FireMedium_L.wav", "fire_medium", 120f, true),
    };

    static void Audio(EnvCatalog cat, bool force)
    {
        // 1) loops + synthesised clips on disk
        int made = 0;
        foreach (var s in Loops)
        {
            string outPath = OutAudio + "/" + s.name + ".wav";
            if (!force && File.Exists(outPath)) continue;
            if (File.Exists(outPath) && Loops.Count(x => x.name == s.name) > 1 && Loops.First(x => x.name == s.name).cat != s.cat) continue;
            if (MakeLoop(s, outPath)) made++;
        }
        if (force || !File.Exists(OutGen + "/smoke_hiss.wav")) WriteWav(OutGen + "/smoke_hiss.wav", SynthHiss(44100), 44100);
        if (force || !File.Exists(OutGen + "/flash_bang.wav")) WriteWav(OutGen + "/flash_bang.wav", SynthBang(44100), 44100);
        if (force || !File.Exists(OutGen + "/dry_fire.wav")) WriteWav(OutGen + "/dry_fire.wav", SynthClick(44100), 44100);
        int steps = CutSteps(force);
        int body = CutBody(force);
        int battle = 0;
        foreach (var b in BattleTakes)
            if (Trim(Other + "/" + b + ".wav", OutAudio + "/battle_" + Tail(b) + ".wav", 8f, 0.8f, force)) battle++;
        AssetDatabase.Refresh();
        Log.Add("ambience loops made: " + made + "; footsteps cut from recordings: " + steps + "; body sounds: " + body + "; far battle bursts: " + battle);

        // 2) import settings
        var shortClips = new List<string>();
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (var p in Loops.Select(s => OutAudio + "/" + s.name + ".wav").Distinct())
                SetAudio(p, AudioClipLoadType.DecompressOnLoad, AudioCompressionFormat.Vorbis, 0.55f, mono: true, preload: false, background: true);
            var shots = new List<string>();
            shots.AddRange(Foot("Grass", "Foliage", "Gravel", "Stone", "Concrete", "Wood", "Metal", "Metal Pipe", "Sand", "Snow", "Water", "Puddle", "Broken Glass"));
            shots.AddRange(Files(CFS + "/Floor", "Floor_step")); shots.AddRange(Files(CFS + "/Forest ground", "Forest_ground_step"));
            shots.AddRange(Files(CFS + "/Ground", "Ground_Step")); shots.AddRange(Files(CFS + "/Rocky_ground", "Rocky_ground_step"));
            foreach (var k in new[] { "Foostep_Grass", "Footstep_Grass_Alternative", "Footstep_Soft_Surface", "Footstep_Mud", "Footstep_Boots", "Footstep_Shoe_On_Street", "Footstep_Wood", "Footstep_Metal", "Footstep_Sand", "Footstep_Deep" })
                shots.AddRange(Files(SG, k + "_"));
            shots.Add(Bg + "/tanweraman-big-thunder-rumble-321631.wav");
            shots.Add(Bg + "/dragon-studio-wind-gust-386158.wav");
            shots.Add(Bg + "/tanweraman-leaves-rustle-03-329001.wav");
            shots.Add(Bg + "/tanweraman-leaves-rustling-2-329002.wav");
            shots.Add(Bg + "/virtualzero-sea-waves-378971.wav");
            shots.Add(OutGen + "/smoke_hiss.wav"); shots.Add(OutGen + "/flash_bang.wav"); shots.Add(OutGen + "/dry_fire.wav");
            shots.AddRange(StepFiles(null));
            shots.AddRange(BodyFiles(""));
            shots.AddRange(BattleTakes.Select(b => OutAudio + "/battle_" + Tail(b) + ".wav"));
            foreach (var p in shots.Distinct())
                if (File.Exists(p)) SetAudio(p, AudioClipLoadType.DecompressOnLoad, AudioCompressionFormat.ADPCM, 1f, mono: true, preload: true, background: false);
            // every weapon / grenade sound: FMOD reads the decoded samples
            int wfix = 0;
            foreach (var p in AssetDatabase.GetDependencies("Assets/_Project/Resources/WeaponCatalog.asset", true))
            {
                if (!(AssetImporter.GetAtPath(p) is AudioImporter ai)) continue;
                var s = ai.defaultSampleSettings;
                if (s.loadType == AudioClipLoadType.DecompressOnLoad) continue;
                s.loadType = AudioClipLoadType.DecompressOnLoad;
                ai.defaultSampleSettings = s;
                EditorUtility.SetDirty(ai); ai.SaveAndReimport(); wfix++;
            }
            Log.Add("weapon clips switched to decompress-on-load: " + wfix);
        }
        finally { AssetDatabase.StopAssetEditing(); }

        // 3) the catalog lists
        AudioClip[] Bed(string c) => Loops.Where(s => s.cat == c).Select(s => Clip(OutAudio + "/" + s.name + ".wav")).Where(x => x != null).Distinct().ToArray();
        cat.dawn = Bed("dawn"); cat.day = Bed("day"); cat.dusk = Bed("dusk"); cat.night = Bed("night");
        cat.wind = Bed("wind"); cat.cold = Bed("cold"); cat.storm = Bed("storm"); cat.rain = Bed("rain");
        cat.ocean = Bed("ocean"); cat.river = Bed("river"); cat.fire = Bed("fire");
        cat.thunder = Clips(Bg + "/tanweraman-big-thunder-rumble-321631.wav");
        cat.gust = Clips(Bg + "/dragon-studio-wind-gust-386158.wav");
        cat.leaves = Clips(Bg + "/tanweraman-leaves-rustle-03-329001.wav", Bg + "/tanweraman-leaves-rustling-2-329002.wav");
        // dry ground keeps only short, dry steps: a step that rings / sloshes on (mud squelch, long foley takes) reads as
        // wading, so those go (mud has its own list, played on soft ground after rain)
        cat.stepGrass = Dry(Clips(Foot("Grass").Concat(Files(SG, "Foostep_Grass_")).Concat(Files(SG, "Footstep_Grass_Alternative_")).Concat(StepFiles("grass")).ToArray()));
        cat.stepFoliage = Dry(Clips(Foot("Foliage").Concat(Files(SG, "Footstep_Soft_Surface_")).ToArray()));
        cat.stepForest = Dry(Clips(Files(CFS + "/Forest ground", "Forest_ground_step").Concat(Foot("Foliage")).ToArray()));
        cat.stepDirt = Dry(Clips(Files(CFS + "/Ground", "Ground_Step").Concat(StepFiles("dirt")).ToArray()));
        cat.stepMud = Clips(Files(SG, "Footstep_Mud_"));
        cat.stepGravel = Dry(Clips(Foot("Gravel").Concat(Files(CFS + "/Rocky_ground", "Rocky_ground_step")).Concat(StepFiles("gravel")).ToArray()));
        cat.stepStone = Dry(Clips(Foot("Stone").Concat(Files(SG, "Footstep_Boots_")).Concat(StepFiles("stone")).ToArray()));
        cat.stepConcrete = Dry(Clips(Foot("Concrete").Concat(Files(CFS + "/Floor", "Floor_step")).Concat(Files(SG, "Footstep_Shoe_On_Street_")).Concat(StepFiles("concrete")).ToArray()));
        cat.stepWood = Dry(Clips(Foot("Wood").Concat(Files(SG, "Footstep_Wood_")).Concat(StepFiles("wood")).ToArray()));
        cat.stepMetal = Clips(Foot("Metal", "Metal Pipe").Concat(Files(SG, "Footstep_Metal_")).Concat(StepFiles("metal")).ToArray());
        cat.stepSand = Dry(Clips(Foot("Sand").Concat(Files(SG, "Footstep_Sand_")).Concat(StepFiles("sand")).ToArray()));
        cat.stepSnow = Dry(Clips(Foot("Snow").Concat(Files(SG, "Footstep_Deep_")).Concat(StepFiles("snow")).ToArray()));
        cat.landThud = Clips(BodyFiles("land"));
        cat.breathRun = Clips(BodyFiles("breath_run"));
        cat.breathRecover = Clips(BodyFiles("breath_recover"));
        cat.stepWater = Clips(Foot("Water").Concat(StepFiles("water")).ToArray());
        cat.stepPuddle = Clips(Foot("Puddle"));
        cat.stepGlass = Clips(Foot("Broken Glass"));
        cat.glassBreak = Clips(Foot("Broken Glass"));
        cat.smokeHiss = Clips(OutGen + "/smoke_hiss.wav");
        cat.dryFire = Clips(OutGen + "/dry_fire.wav");
        cat.supplyPickup = Clips(ArmoryGuns.WeaponAudio + ArmoryGuns.LoadGun + ".wav", Store + "/FreeWeaponSFX_v1.1/AssaultRifle/Foley/sfx_wpn_ar_foley_equip_02.wav");
        cat.battleFar = Clips(BattleTakes.Select(b => OutAudio + "/battle_" + Tail(b) + ".wav"));
        cat.bang = Clips(OutGen + "/flash_bang.wav");
        Log.Add($"audio: dawn {cat.dawn.Length} day {cat.day.Length} dusk {cat.dusk.Length} night {cat.night.Length} wind {cat.wind.Length} cold {cat.cold.Length} storm {cat.storm.Length} rain {cat.rain.Length} ocean {cat.ocean.Length} river {cat.river.Length} fire {cat.fire.Length}");
        Log.Add($"body: land {cat.landThud.Length} breath run {cat.breathRun.Length} recover {cat.breathRecover.Length}; mud {cat.stepMud.Length}");
        Log.Add($"steps: grass {cat.stepGrass.Length} forest {cat.stepForest.Length} dirt {cat.stepDirt.Length} gravel {cat.stepGravel.Length} stone {cat.stepStone.Length} concrete {cat.stepConcrete.Length} wood {cat.stepWood.Length} metal {cat.stepMetal.Length} sand {cat.stepSand.Length} snow {cat.stepSnow.Length} water {cat.stepWater.Length} puddle {cat.stepPuddle.Length}");
    }

    static IEnumerable<string> Foot(params string[] kinds)
    {
        foreach (var k in kinds) for (int i = 1; i <= 2; i++) yield return JDS + k + " - " + i + ").wav";
    }

    static IEnumerable<string> Files(string dir, string prefix)
    {
        if (!Directory.Exists(dir)) return new string[0];
        return Directory.GetFiles(dir, prefix + "*.wav").Select(p => p.Replace('\\', '/')).Where(p => Path.GetFileName(p).StartsWith(prefix)).OrderBy(p => p);
    }

    static AudioClip Clip(string p) => AssetDatabase.LoadAssetAtPath<AudioClip>(p);
    static AudioClip[] Clips(params string[] paths) => paths.Select(Clip).Where(c => c != null).ToArray();
    static AudioClip[] Clips(IEnumerable<string> paths) => Clips(paths.ToArray());

    static void SetAudio(string path, AudioClipLoadType load, AudioCompressionFormat fmt, float quality, bool mono, bool preload, bool background)
    {
        if (!(AssetImporter.GetAtPath(path) is AudioImporter ai)) return;
        var s = ai.defaultSampleSettings;
        bool same = s.loadType == load && s.compressionFormat == fmt && Mathf.Approximately(s.quality, quality) && ai.forceToMono == mono
                    && s.preloadAudioData == preload && ai.loadInBackground == background;
        if (same) return;
        s.loadType = load; s.compressionFormat = fmt; s.quality = quality; s.preloadAudioData = preload;
        ai.defaultSampleSettings = s;
        ai.forceToMono = mono; ai.loadInBackground = background;
        EditorUtility.SetDirty(ai);
        ai.SaveAndReimport();
    }

    // ------------------------------------------------------------------ loops
    static bool MakeLoop(LoopSpec s, string outPath)
    {
        float[] mono; int rate;
        if (!ReadMono(s.src, s.seconds + 4f, out mono, out rate)) { Log.Add("loop source missing / unreadable: " + s.src); return false; }
        float[] loop;
        if (s.seamless || mono.Length < rate * 4) loop = mono;
        else
        {
            int xf = Mathf.Min((int)(2.5f * rate), mono.Length / 6);
            loop = new float[mono.Length - xf];
            Array.Copy(mono, 0, loop, 0, loop.Length);
            // the tail fades into the head: the end of the loop runs straight on into its start
            for (int i = 0; i < xf; i++)
            {
                float t = i / (float)xf;
                loop[i] = mono[i] * Mathf.Sqrt(t) + mono[mono.Length - xf + i] * Mathf.Sqrt(1f - t);
            }
        }
        // even loudness (about -19 dBFS RMS), peaks kept under -1 dB
        double sum = 0; float peak = 0f;
        foreach (var v in loop) { sum += v * v; peak = Mathf.Max(peak, Mathf.Abs(v)); }
        float rms = (float)Math.Sqrt(sum / Math.Max(1, loop.Length));
        float gain = rms > 1e-5f ? 0.11f / rms : 1f;
        if (peak * gain > 0.89f) gain = 0.89f / Mathf.Max(peak, 1e-5f);
        for (int i = 0; i < loop.Length; i++) loop[i] *= gain;
        WriteWav(outPath, loop, rate);
        return true;
    }

    // Reads up to `seconds` of a sound as mono, from about a third into the file (past any intro).
    static bool ReadMono(string path, float seconds, out float[] mono, out int rate)
    {
        mono = null; rate = 44100;
        if (path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) && File.Exists(path) && ReadWav(path, seconds, out mono, out rate)) return true;
        // anything else (ogg ...): let Unity decode it
        // (decoded samples can only be read from a decompress-on-load clip)
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        if (clip == null) return false;
        if (clip.loadType != AudioClipLoadType.DecompressOnLoad && AssetImporter.GetAtPath(path) is AudioImporter ai)
        {
            // per-platform overrides (often "Streaming") win over the default settings
            foreach (var plat in new[] { "Standalone", "WebGL", "iOS", "Android", "tvOS", "PS4", "PS5", "XboxOne", "GameCoreXboxOne", "GameCoreScarlett", "Switch", "WindowsStoreApps" })
                if (ai.ContainsSampleSettingsOverride(plat)) ai.ClearSampleSettingOverride(plat);
            var st = ai.defaultSampleSettings; st.loadType = AudioClipLoadType.DecompressOnLoad; ai.defaultSampleSettings = st;
            ai.SaveAndReimport();
            clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null || clip.loadType != AudioClipLoadType.DecompressOnLoad) return false;
        }
        if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
        int ch = clip.channels; rate = clip.frequency;
        int want = Mathf.Min(clip.samples, (int)(seconds * rate));
        int start = clip.samples > want ? (int)((clip.samples - want) * 0.33f) : 0;
        var buf = new float[want * ch];
        if (!clip.GetData(buf, start)) return false;
        mono = new float[want];
        for (int i = 0; i < want; i++) { float a = 0f; for (int c = 0; c < ch; c++) a += buf[i * ch + c]; mono[i] = a / ch; }
        return true;
    }

    public static bool ReadWav(string path, float seconds, out float[] mono, out int rate)
    {
        mono = null; rate = 44100;
        using (var f = File.OpenRead(path))
        using (var r = new BinaryReader(f))
        {
            if (new string(r.ReadChars(4)) != "RIFF") return false;
            r.ReadInt32();
            if (new string(r.ReadChars(4)) != "WAVE") return false;
            int tag = 0, ch = 0, bits = 0, align = 0;
            while (f.Position + 8 <= f.Length)
            {
                string id = new string(r.ReadChars(4));
                int len = r.ReadInt32();
                if (id == "fmt ")
                {
                    long at = f.Position;
                    tag = r.ReadUInt16(); ch = r.ReadUInt16(); rate = r.ReadInt32(); r.ReadInt32(); align = r.ReadUInt16(); bits = r.ReadUInt16();
                    if (tag == 0xFFFE && len >= 26) { r.ReadUInt16(); r.ReadUInt16(); r.ReadUInt32(); tag = r.ReadUInt16(); }
                    f.Position = at + len + (len & 1);
                }
                else if (id == "data")
                {
                    if (ch <= 0 || align <= 0 || (tag != 1 && tag != 3)) return false;
                    long frames = len / align;
                    long want = Math.Min(frames, (long)(seconds * rate));
                    long start = frames > want ? (long)((frames - want) * 0.33f) : 0;
                    f.Position += start * align;
                    var bytes = r.ReadBytes((int)(want * align));
                    int n = bytes.Length / align;
                    mono = new float[n];
                    int bps = bits / 8;
                    for (int i = 0; i < n; i++)
                    {
                        float acc = 0f;
                        for (int c = 0; c < ch; c++)
                        {
                            int o = i * align + c * bps;
                            float v;
                            if (tag == 3 && bits == 32) v = BitConverter.ToSingle(bytes, o);
                            else if (bits == 16) v = BitConverter.ToInt16(bytes, o) / 32768f;
                            else if (bits == 24) v = ((bytes[o] | (bytes[o + 1] << 8) | (bytes[o + 2] << 16)) << 8 >> 8) / 8388608f;
                            else if (bits == 32) v = BitConverter.ToInt32(bytes, o) / 2147483648f;
                            else if (bits == 8) v = (bytes[o] - 128) / 128f;
                            else return false;
                            acc += v;
                        }
                        mono[i] = acc / ch;
                    }
                    return true;
                }
                else f.Position += len + (len & 1);
            }
        }
        return false;
    }

    public static void WriteWav(string path, float[] data, int rate)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using (var f = File.Create(path))
        using (var w = new BinaryWriter(f))
        {
            int bytes = data.Length * 2;
            w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVE".ToCharArray());
            w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write("data".ToCharArray()); w.Write(bytes);
            foreach (var v in data) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v * 32767f), -32768, 32767));
        }
    }

    // ------------------------------------------------------------------ recordings cut to size
    /// <summary>
    /// A mono copy of a recording without its leading silence and quiet tail, at most maxLen seconds
    /// (a longer one fades out), peak-normalised. False when the source is missing or unreadable.
    /// </summary>
    public static bool Trim(string src, string dst, float maxLen, float peak, bool force = false, float tighten = 0f)
    {
        if (!force && File.Exists(dst)) return true;
        if (!File.Exists(src) || !ReadWav(src, 3600f, out var m, out int rate) || m == null || m.Length == 0) return false;
        float pk = 0f;
        foreach (var v in m) pk = Mathf.Max(pk, Mathf.Abs(v));
        if (pk < 1e-4f) return false;
        int st = 0;
        while (st < m.Length && Mathf.Abs(m[st]) < pk * 0.03f) st++;
        st = Mathf.Max(0, st - (int)(rate * 0.003f));
        int en = m.Length - 1;
        while (en > st && Mathf.Abs(m[en]) < pk * 0.002f) en--;
        en = Mathf.Min(m.Length, en + (int)(rate * 0.02f));
        var body = new List<float>(en - st);
        if (tighten > 0f)
        {
            // pauses (10 ms windows under -34 dB) longer than `tighten` are cut down to it
            int w = Mathf.Max(1, (int)(rate * 0.01f)), keep = Mathf.Max(w, (int)(rate * tighten));
            int i = st;
            while (i < en)
            {
                int j = i;
                while (j < en && WinPeak(m, j, Mathf.Min(en, j + w)) < pk * 0.02f) j = Mathf.Min(en, j + w);
                if (j - i > keep)
                {
                    for (int q = i; q < i + keep / 2; q++) body.Add(m[q]);
                    for (int q = j - keep / 2; q < j; q++) body.Add(m[q]);
                    i = j;
                }
                else if (j > i) { for (int q = i; q < j; q++) body.Add(m[q]); i = j; }
                else { int e2 = Mathf.Min(en, i + w); for (int q = i; q < e2; q++) body.Add(m[q]); i = e2; }
            }
        }
        else for (int i = st; i < en; i++) body.Add(m[i]);
        int max = (int)(rate * maxLen);
        bool cut = body.Count > max;
        var o = new float[cut ? max : body.Count];
        float g = peak / pk;
        int fade = Mathf.Max(1, cut ? Mathf.Min(o.Length / 3, (int)(rate * 0.6f)) : Mathf.Min(o.Length / 4, (int)(rate * 0.015f)));
        for (int i = 0; i < o.Length; i++)
        {
            int left = o.Length - i;
            float f = left < fade ? 0.5f - 0.5f * Mathf.Cos(Mathf.PI * left / fade) : 1f;
            o[i] = body[i] * g * f;
        }
        WriteWav(dst, o, rate);
        return true;
    }

    static float WinPeak(float[] m, int a, int b)
    {
        float p = 0f;
        for (int i = a; i < b; i++) p = Mathf.Max(p, Mathf.Abs(m[i]));
        return p;
    }

    static string Tail(string file) => file.Substring(file.LastIndexOf('-') + 1);

    // far-off machine-gun fire for the trench ambience (Ambience plays them quiet and muffled)
    static readonly string[] BattleTakes =
    {
        "beetpro-machin-gun-ak47-sound-effect-6-11004", "dragon-studio-machine-gun-sfx-631486",
        "freesound_community-m4-assault-rifle-long-burst-102682", "foisal72-gun-fire-346766",
    };

    // Walking / running recordings: which footstep list each joins and how many single steps to take from it.
    // The plain "running" takes have no surface in the name; they are hard ground (dull, clean thuds).
    static readonly (string file, string kind, int max)[] StepTakes =
    {
        ("freesound_community-running-in-grass-6237", "grass", 7),
        ("audiopapkin-running-on-gravel-301880", "gravel", 16),
        ("bubu07audio-running-on-sand-357373", "sand", 9),
        ("daisymw-running-in-snow-530133", "snow", 12),
        ("spinopel-running-in-wet-snow-290830", "snow", 10),
        ("spinopel-running-on-dirt-road-345729", "dirt", 14),
        ("freesound_community-concrete-footsteps-6752", "concrete", 16),
        ("freesound_community-running-1-6846", "concrete", 6),
        ("freesound_community-running-footsteps-87469", "concrete", 6),
        ("soumages-running-363346", "concrete", 6),
        ("freesound_community-running-sounds-6003", "stone", 10),
        ("freesound_community-footsteps-on-metal-101463", "metal", 4),
        ("freesound_community-running-on-metal-74791", "metal", 14),
        ("thumblegray-running-on-the-floor-359909", "wood", 10),
        ("alex_jauk-walking-in-water-199418", "water", 12),
    };

    static IEnumerable<string> StepFiles(string kind)
    {
        string dir = kind == null ? OutSteps : OutSteps + "/" + kind;
        if (!Directory.Exists(dir)) return new string[0];
        return Directory.GetFiles(dir, "*.wav", kind == null ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
            .Select(p => p.Replace('\\', '/')).OrderBy(p => p);
    }

    // ------------------------------------------------------------------ body sounds (Audio/BackGroundSounds)
    public const string OutBody = OutGen + "/Body";
    const string BodyCutVersion = "3";   // (ReadWav starts a third of the way in when asked for less than the whole take)

    static IEnumerable<string> BodyFiles(string prefix)
    {
        if (!Directory.Exists(OutBody)) return new string[0];
        return Directory.GetFiles(OutBody, prefix + "*.wav").Select(p => p.Replace('\\', '/')).OrderBy(p => p);
    }

    // Short, dry steps only (see FootstepSurvey: t20 = how long it rings after the hit, tail = energy 120 ms on).
    // Keeps at least the 4 driest, so no surface ends up empty.
    static AudioClip[] Dry(AudioClip[] clips)
    {
        var m = clips.Select(c => (c, f: FootstepSurvey.Measure(c))).ToList();
        var keep = m.Where(x => x.f.len > 0f && x.f.t20 < 0.19f && x.f.tail < 0.10f).Select(x => x.c).ToList();
        if (keep.Count < 4) keep = m.OrderBy(x => x.f.t20 + x.f.tail).Take(4).Select(x => x.c).ToList();
        if (keep.Count < clips.Length) Log.Add($"dry steps: kept {keep.Count}/{clips.Length} of {(clips.Length > 0 ? clips[0].name : "-")}..");
        return keep.ToArray();
    }

    // The breath / jump recordings: landings, a sprint breathing loop, catching the breath.
    static int CutBody(bool force)
    {
        string stamp = OutBody + "/cut_version.txt";
        if (!force && File.Exists(stamp) && File.ReadAllText(stamp).Trim() == BodyCutVersion) return 0;
        if (Directory.Exists(OutBody))
            foreach (var o in Directory.GetFiles(OutBody, "*.wav")) AssetDatabase.DeleteAsset(o.Replace('\\', '/'));
        Directory.CreateDirectory(OutBody);
        int made = 0;
        void Save(string name, float[] d, int rate, float peak)
        {
            if (d == null || d.Length < rate / 20) return;
            Shape(d, rate, peak, 0.004f, 0.25f);
            WriteWav($"{OutBody}/{name}.wav", d, rate);
            made++;
        }
        // sprint breathing: the whole hard-breathing take, as one loop (quiet recording: normalised)
        if (ReadWav(Bg + "/u_hn60smked5-sound-effect-breathing-hard-122341.wav", 30f, out var br, out int brR))
        {
            int st = Mathf.Max(0, Lead(br, brR) - brR / 20);
            var loop = br.Skip(st).ToArray();
            Shape(loop, brR, 0.7f, 0.03f, 0.04f);
            WriteWav(OutBody + "/breath_run_01.wav", loop, brR); made++;
        }
        // catching the breath after a long run
        int r = 1;
        foreach (var f in new[] { "ribhavagrawal-heavy-breathing-sound-effect-type-02-294195", "ribhavagrawal-heavy-breathing-sound-effect-type-03-294201" })
            if (ReadWav(Bg + "/" + f + ".wav", 30f, out var m, out int rate))
            {
                int st = Mathf.Max(0, Lead(m, rate) - rate / 10);
                Save($"breath_recover_{r++:00}", m.Skip(st).Take(rate * 6).ToArray(), rate, 0.7f);
            }
        if (ReadWav(Bg + "/stuiestu-male-deep-breath-457556.wav", 60f, out var deep, out int deepR))
        {
            int st = Mathf.Max(0, Lead(deep, deepR) - deepR / 20);
            Save($"breath_recover_{r++:00}", deep.Skip(st).Take((int)(deepR * 3.2f)).ToArray(), deepR, 0.7f);
        }
        // landings: each impact of the jump-landing take, the single jump and the jump on a wooden floor
        int l = 1;
        if (ReadWav(Bg + "/freesound_community-jump-landing-30946.wav", 60f, out var jl, out int jlR))
            foreach (var c in Events(jl, jlR, 0.22f, 1.2f, 0.03f, 0.55f).Take(6)) Save($"land_{l++:00}", c, jlR, 0.75f);
        foreach (var f in new[] { "freesound_community-jumping_1-6452", "freesound_community-jumping-on-wooden-floor-41234" })
            if (ReadWav(Bg + "/" + f + ".wav", 10f, out var m, out int rate))
                foreach (var c in Events(m, rate, 0.3f, 1f, 0.03f, 0.55f).Take(1)) Save($"land_{l++:00}", c, rate, 0.75f);
        File.WriteAllText(stamp, BodyCutVersion);
        return made;
    }

    // first 10 ms frame louder than 15% of the loudest
    static int Lead(float[] m, int rate)
    {
        var e = Env10(m, rate, out int win);
        float pk = e.Length > 0 ? e.Max() : 0f;
        for (int k = 0; k < e.Length; k++) if (e[k] > 0.15f * pk) return k * win;
        return 0;
    }

    static float[] Env10(float[] m, int rate, out int win)
    {
        win = Mathf.Max(8, rate / 100);
        var e = new float[m.Length / win];
        for (int k = 0; k < e.Length; k++) { double s = 0; for (int j = 0; j < win; j++) { float v = m[k * win + j]; s += v * v; } e[k] = (float)Math.Sqrt(s / win); }
        return e;
    }

    // separate sounds (louder than thr of the loudest, at least gap s apart), each from pre s before it, len s long;
    // loudest first
    static List<float[]> Events(float[] m, int rate, float thr, float gap, float pre, float len)
    {
        var e = Env10(m, rate, out int win);
        float pk = e.Length > 0 ? e.Max() : 0f;
        var hits = new List<(int k, float p)>(); int last = -99999, g = (int)(gap * 100f);
        for (int k = 1; k < e.Length; k++)
            if (e[k] > thr * pk && e[k - 1] <= thr * pk && k - last >= g)
            {
                float p = 0f; for (int j = k; j < Mathf.Min(e.Length, k + 20); j++) p = Mathf.Max(p, e[j]);
                hits.Add((k, p)); last = k;
            }
        return hits.OrderByDescending(h => h.p).Select(h =>
        {
            int st = Mathf.Max(0, h.k * win - (int)(pre * rate)), n = Mathf.Min(m.Length - st, (int)(len * rate));
            var c = new float[n]; Array.Copy(m, st, c, 0, n); return c;
        }).ToList();
    }

    // normalise to peak, fade in fin s, fade out the last fout share
    static void Shape(float[] d, int rate, float peak, float fin, float fout)
    {
        float p = 1e-6f; foreach (var v in d) p = Mathf.Max(p, Mathf.Abs(v));
        int a = Mathf.Max(1, (int)(fin * rate)), b = Mathf.Max(1, fout < 1f && fout > 0.06f ? (int)(d.Length * fout) : (int)(fout * rate));
        for (int i = 0; i < d.Length; i++)
        {
            float f = i < a ? i / (float)a : 1f;
            int left = d.Length - i;
            if (left < b) f *= 0.5f - 0.5f * Mathf.Cos(Mathf.PI * left / b);
            d[i] *= f * peak / p;
        }
    }

    const string StepCutVersion = "2";      // bump to cut the steps again with changed settings

    static int CutSteps(bool force)
    {
        string stamp = OutSteps + "/cut_version.txt";
        if (!File.Exists(stamp) || File.ReadAllText(stamp).Trim() != StepCutVersion) force = true;
        int made = 0;
        foreach (var t in StepTakes)
        {
            string src = Other + "/" + t.file + ".wav", dir = OutSteps + "/" + t.kind, tag = Tail(t.file);
            if (!File.Exists(src)) continue;
            var old = Directory.Exists(dir) ? Directory.GetFiles(dir, tag + "_*.wav") : new string[0];
            if (!force && old.Length > 0) continue;
            foreach (var o in old) AssetDatabase.DeleteAsset(o.Replace('\\', '/'));
            if (!ReadWav(src, 3600f, out var m, out int rate) || m == null) { Log.Add("unreadable step recording: " + t.file); continue; }
            var cuts = StepCuts(m, rate, t.kind == "water" ? 0.62f : 0.34f);
            // spread the picks over the whole take
            int take = Mathf.Min(t.max, cuts.Count);
            Directory.CreateDirectory(dir);
            for (int i = 0; i < take; i++)
            {
                var c = cuts[(int)((i + 0.5f) * cuts.Count / take)];
                WriteWav($"{dir}/{tag}_{i + 1:00}.wav", c, rate);
                made++;
            }
        }
        Directory.CreateDirectory(OutSteps);
        File.WriteAllText(stamp, StepCutVersion);
        return made;
    }

    // Single steps out of a walking / running take: onsets on a 10 ms envelope (high-passed at 80 Hz, so wind
    // rumble does not count), each step from just before its rise up to the next one (maxLen at most), faded
    // out and normalised; the odd quiet scuff and clipped step are dropped.
    static List<float[]> StepCuts(float[] m, int rate, float maxLen)
    {
        var cuts = new List<float[]>();
        int n = m.Length;
        var hp = new float[n];
        float rc = 1f / (2f * Mathf.PI * 80f), a = rc / (rc + 1f / rate), prev = 0f, y = 0f;
        for (int i = 0; i < n; i++) { y = a * (y + m[i] - prev); prev = m[i]; hp[i] = y; }
        int win = Mathf.Max(8, (int)(rate * 0.010f)), hop = Mathf.Max(4, (int)(rate * 0.005f));
        int frames = (n - win) / hop;
        if (frames < 60) return cuts;
        var e = new float[frames];
        for (int k = 0; k < frames; k++)
        {
            double s = 0; int o = k * hop;
            for (int j = 0; j < win; j++) { float v = hp[o + j]; s += v * v; }
            e[k] = (float)Math.Sqrt(s / win);
        }
        var sorted = (float[])e.Clone(); Array.Sort(sorted);
        float gate = 0.12f * sorted[(int)(frames * 0.95f)];
        var on = new List<int>(); int last = -9999, gap = (int)(0.22f * rate / hop);
        for (int k = 30; k < frames; k++)
        {
            float bg = 0f;
            for (int j = k - 30; j < k - 4; j++) bg += e[j];
            bg = bg / 26f + 1e-6f;
            if (e[k] > gate && e[k] / bg > 2.2f && k - last >= gap) { on.Add(k); last = k; }
        }
        var raw = new List<float[]>(); var peaks = new List<float>();
        for (int i = 0; i < on.Count; i++)
        {
            // the step's main impact: the loudest frame within 150 ms of the onset (a scuff can come first)
            int k = on[i], hit = k;
            float pk = e[k];
            for (int j = k; j < Mathf.Min(frames, k + 30); j++) if (e[j] > pk) { pk = e[j]; hit = j; }
            int b = hit;
            while (b > Mathf.Max(0, hit - 8) && e[b - 1] > 0.3f * pk) b--;
            int st = Mathf.Max(0, b * hop - (int)(rate * 0.005f));
            int next = i + 1 < on.Count ? Mathf.Max(st, (on[i + 1] - 6) * hop) : n;
            int en = Mathf.Min(n, Mathf.Min(st + (int)(rate * maxLen), next));
            if (en - st < rate * 0.08f) continue;
            var c = new float[en - st];
            Array.Copy(m, st, c, 0, c.Length);
            float p = 0f;
            foreach (var v in c) p = Mathf.Max(p, Mathf.Abs(v));
            raw.Add(c); peaks.Add(p);
        }
        if (raw.Count == 0) return cuts;
        float med = peaks.OrderBy(p => p).ElementAt(peaks.Count / 2);
        for (int i = 0; i < raw.Count; i++)
        {
            if (peaks[i] < 0.35f * med || peaks[i] > 0.995f || peaks[i] < 1e-4f) continue;
            var c = raw[i];
            float g = 0.65f / peaks[i];
            int fin = Mathf.Max(1, Mathf.Min(c.Length, (int)(rate * 0.002f))), fout = Mathf.Max(1, (int)(c.Length * 0.3f));
            for (int j = 0; j < c.Length; j++)
            {
                float f = j < fin ? j / (float)fin : 1f;
                int left = c.Length - j;
                if (left < fout) f *= 0.5f - 0.5f * Mathf.Cos(Mathf.PI * left / fout);
                c[j] *= g * f;
            }
            cuts.Add(c);
        }
        return cuts;
    }

    // an empty gun: the trigger breaking and the hammer snapping on nothing (short metallic clicks, a little body)
    static float[] SynthClick(int rate)
    {
        int n = (int)(rate * 0.12f);
        var d = new float[n];
        var rng = new System.Random(77);
        void Hit(float t0, float amp, float f1, float f2, float decay)
        {
            int s0 = (int)(t0 * rate);
            for (int i = s0; i < n; i++)
            {
                float t = (i - s0) / (float)rate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t / 0.0015f);
                d[i] += amp * Mathf.Exp(-t / decay) * (0.55f * Mathf.Sin(2f * Mathf.PI * f1 * t) + 0.35f * Mathf.Sin(2f * Mathf.PI * f2 * t)) + amp * 0.4f * noise;
            }
        }
        Hit(0.004f, 0.3f, 2300f, 5100f, 0.005f);    // trigger break
        Hit(0.032f, 0.9f, 3400f, 7300f, 0.008f);    // hammer fall
        Hit(0.032f, 0.35f, 420f, 950f, 0.016f);     // the frame thumps a little
        float pk = 1e-6f;
        foreach (var v in d) pk = Mathf.Max(pk, Mathf.Abs(v));
        for (int i = 0; i < n; i++) d[i] *= 0.8f / pk;
        return d;
    }

    // a smoke can venting: hissing noise, quick start, slow fade
    static float[] SynthHiss(int rate)
    {
        var rnd = new System.Random(7);
        int n = rate * 7;
        var d = new float[n];
        float lp = 0f, hp = 0f, prev = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float x = (float)(rnd.NextDouble() * 2.0 - 1.0);
            lp += (x - lp) * 0.55f;                 // soften the top
            hp = 0.97f * (hp + lp - prev); prev = lp; // and the bottom
            float env = Mathf.Clamp01(t / 0.08f) * (t < 1.2f ? 1f : Mathf.Lerp(1f, 0.55f, (t - 1.2f) / 4f)) * Mathf.Clamp01((7f - t) / 1.5f);
            float flutter = 0.85f + 0.15f * Mathf.Sin(t * 37f) * Mathf.Sin(t * 5.3f);
            d[i] = hp * env * flutter * 0.6f;
        }
        return d;
    }

    // a flash-bang: a hard crack with a short low thump under it
    static float[] SynthBang(int rate)
    {
        var rnd = new System.Random(11);
        int n = (int)(rate * 1.6f);
        var d = new float[n];
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float x = (float)(rnd.NextDouble() * 2.0 - 1.0);
            lp += (x - lp) * 0.35f;
            float crack = x * Mathf.Exp(-t * 38f) * 0.9f + lp * Mathf.Exp(-t * 9f) * 0.5f;
            float thump = Mathf.Sin(2f * Mathf.PI * (55f + 40f * Mathf.Exp(-t * 18f)) * t) * Mathf.Exp(-t * 7f) * 0.8f;
            float tail = lp * Mathf.Exp(-t * 2.2f) * 0.15f;
            d[i] = Mathf.Clamp(crack + thump + tail, -0.98f, 0.98f);
        }
        return d;
    }

    // ================================================================== effects
    static void Effects(EnvCatalog cat)
    {
        var smokeShader = Shader.Find("NoMansLand/ParticleSmoke");
        var fireShader = Shader.Find("NoMansLand/ParticleFire");
        var dot = SoftTexture("tex_env_softdot", 64, (u, v) => Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v)), 1.8f));
        var puff = SoftTexture("tex_env_puff", 128, Puff);
        var line = SoftTexture("tex_env_bolt", 64, (u, v) => Mathf.Exp(-v * v * 9f));
        var rainTex = AssetDatabase.LoadAssetAtPath<Texture2D>(Store + "/RainMaker/Prefab/RainTexture.png");
        var rainMat = Mat("M_Env_RainStreak", smokeShader, rainTex != null ? rainTex : (Texture)line);
        var mistMat = Mat("M_Env_RainMist", smokeShader, puff);
        var dropMat = Mat("M_Env_RainDrop", smokeShader, dot);
        var snowMat = Mat("M_Env_Snow", smokeShader, dot);
        cat.smokeMat = Mat("M_Env_GrenadeSmoke", smokeShader, puff);
        cat.boltMat = Mat("M_Env_Bolt", fireShader, line);
        cat.boltMat.SetFloat("_Intensity", 9f);

        // rain: RainMaker (its script / wind zone out, URP materials in) and Rainy VFX (a dense streak box)
        var rains = new List<GameObject>();
        var rm = Copy(Store + "/RainMaker/Prefab/RainPrefab.prefab", "Env_Rain_RainMaker", root =>
        {
            foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                if (mb != null && mb.GetType().Name.EndsWith("RainScript")) Object.DestroyImmediate(mb);
            foreach (var wz in root.GetComponentsInChildren<WindZone>(true)) Object.DestroyImmediate(wz.gameObject);
            foreach (var r in root.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                string n = r.name.ToLowerInvariant();
                r.sharedMaterial = n.Contains("mist") ? mistMat : n.Contains("explosion") ? dropMat : rainMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            }
        });
        if (rm != null) rains.Add(rm);
        var rv = Copy(Store + "/Rainy VFX/Prefab/Particle System (1).prefab", "Env_Rain_Streaks", root =>
        {
            root.transform.localPosition = new Vector3(0f, 16f, 0f);
            root.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            foreach (var p in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = p.main;
                main.startSpeed = new ParticleSystem.MinMaxCurve(17f, 21f);
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.3f);
                main.startSize3D = false;
                main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.028f);
                main.startColor = new Color(0.78f, 0.82f, 0.88f, 0.42f);
                main.gravityModifier = 0.3f;
                main.maxParticles = 6000;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var sh = p.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(48f, 48f, 0.5f);
                sh.rotation = Vector3.zero; sh.position = Vector3.zero; sh.randomDirectionAmount = 0f;
                var em = p.emission; em.rateOverTime = 4200f;
                var r = p.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Stretch; r.lengthScale = 1f; r.velocityScale = 0.045f;
                r.sharedMaterial = rainMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            }
        });
        if (rv != null) rains.Add(rv);
        cat.rainFx = rains.ToArray();
        cat.snowFx = Snow(snowMat);

        // fire / explosion / smoke / splash (cleaned copies)
        cat.fireSmall = Many(("VFX_Fire_01_Small", VF), ("VFX_Fire_01_Small_Simple", VF), ("TinyFlames", PP + "/Fire & Explosion Effects/Prefabs"));
        cat.fireMedium = Many(("VFX_Fire_01_Medium", VF), ("VFX_Fire_01_Medium_Simple", VF), ("MediumFlames", PP + "/Fire & Explosion Effects/Prefabs"));
        cat.fireFloor = Many(("VFX_Fire_Floor_01", VF), ("VFX_Fire_Floor_01_Simple", VF), ("VFX_Fire_Floor_02", VF), ("VFX_Fire_Floor_02_Simple", VF));
        // the pack's demo prefabs loop (a 2 s cycle, prewarmed): one-shot effects must burst once, from the start
        cat.explosions = Many(Blast, ("BigExplosion", PP + "/Fire & Explosion Effects/Prefabs"), ("SmallExplosion", PP + "/Fire & Explosion Effects/Prefabs"));
        cat.smokeCloud = Copy(PP + "/Smoke & Steam Effects/Prefabs/SmokeEffect.prefab", "Env_SmokePlume", null);
        cat.waterSplash = Copy(PP + "/Water Effects/Prefabs/BigSplash.prefab", "Env_WaterSplash", OneShot);
        cat.fireflies = Copy(PP + "/Misc Effects/Prefabs/FireFlies.prefab", "Env_FireFlies", null);
        Log.Add($"fx: rain {cat.rainFx.Length} fireSmall {cat.fireSmall.Length} fireMedium {cat.fireMedium.Length} fireFloor {cat.fireFloor.Length} explosions {cat.explosions.Length}");
    }

    static GameObject[] Many(params (string name, string dir)[] items) => Many(null, items);

    static GameObject[] Many(Action<GameObject> tweak, params (string name, string dir)[] items)
    {
        var list = new List<GameObject>();
        foreach (var (name, dir) in items)
        {
            var pf = Copy(dir + "/" + name + ".prefab", "Env_" + name, tweak);
            if (pf != null) list.Add(pf);
        }
        return list.ToArray();
    }

    // Every particle system plays once from its first frame (no loop, no prewarm).
    static void OneShot(GameObject root)
    {
        foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true))
        {
            var main = ps.main;
            main.loop = false; main.prewarm = false;
        }
    }

    // A grenade blast: one-shot, without the pack's glassy shockwave dome (it reads as a second, bubble-shaped flash).
    static void Blast(GameObject root)
    {
        OneShot(root);
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t != root.transform && t.name.StartsWith("Shockwave")) t.gameObject.SetActive(false);
    }

    // A clean copy of a pack prefab: no missing scripts, no audio of its own (ours plays through FMOD).
    static GameObject Copy(string src, string name, Action<GameObject> tweak)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(src) == null) { Log.Add("prefab missing: " + src); return null; }
        var root = PrefabUtility.LoadPrefabContents(src);
        try
        {
            int missing = 0;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) missing += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
            foreach (var a in root.GetComponentsInChildren<AudioSource>(true)) Object.DestroyImmediate(a);
            tweak?.Invoke(root);
            var pf = PrefabUtility.SaveAsPrefabAsset(root, OutFx + "/" + name + ".prefab");
            if (missing > 0) Log.Add(name + ": removed " + missing + " missing scripts");
            return pf;
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static GameObject Snow(Material mat)
    {
        var root = new GameObject("Env_Snow");
        try
        {
            root.transform.localPosition = new Vector3(0f, 14f, 0f);
            root.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var ps = root.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = true; main.duration = 5f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(8f, 11f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.08f);
            main.startColor = new Color(1f, 1f, 1f, 0.9f);
            main.gravityModifier = 0.02f;
            main.maxParticles = 6000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 650f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(46f, 46f, 0.5f);
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.55f; noise.frequency = 0.35f; noise.scrollSpeed = 0.25f; noise.quality = ParticleSystemNoiseQuality.Low;
            var r = root.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard; r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            return PrefabUtility.SaveAsPrefabAsset(root, OutFx + "/Env_Snow.prefab");
        }
        finally { Object.DestroyImmediate(root); }
    }

    static Material Mat(string name, Shader sh, Texture tex)
    {
        string p = OutMat + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, p); }
        else m.shader = sh;
        if (tex != null) m.SetTexture("_MainTex", tex);
        EditorUtility.SetDirty(m);
        return m;
    }

    static float Puff(float u, float v)
    {
        float r = Mathf.Sqrt(u * u + v * v);
        float n = 0.6f * Mathf.PerlinNoise(u * 3f + 7f, v * 3f + 3f) + 0.4f * Mathf.PerlinNoise(u * 7f + 1f, v * 7f + 9f);
        return Mathf.Clamp01((1f - r) * 1.6f) * Mathf.Lerp(0.55f, 1f, n) * Mathf.Clamp01(1f - r);
    }

    static Texture2D SoftTexture(string name, int size, Func<float, float, float> alpha)
    {
        string p = OutMat + "/" + name + ".png";
        if (!File.Exists(p))
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                    px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha(u, v)));
                }
            t.SetPixels(px); t.Apply();
            File.WriteAllBytes(p, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(p);
            if (AssetImporter.GetAtPath(p) is TextureImporter ti)
            {
                ti.alphaIsTransparency = true; ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Clamp; ti.sRGBTexture = true;
                ti.SaveAndReimport();
            }
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    }

    // ================================================================== grenades
    static void Grenades(EnvCatalog cat)
    {
        GameObject G(string rel) => AssetDatabase.LoadAssetAtPath<GameObject>(Nades + "/" + rel);
        cat.fragModels = new[]
        {
            ArmoryBuild.Wrap(G("M26/Grenade_M26.fbx"), "FX_Frag_M26", 0.115f),
            ArmoryBuild.Wrap(G("M67/Grenade_M67.fbx"), "FX_Frag_M67", 0.1f),
            ArmoryBuild.Wrap(G("Mk2/Grenade_Mk2.fbx"), "FX_Frag_Mk2", 0.115f),
        }.Where(x => x != null).ToArray();
        cat.flashModel = ArmoryBuild.Wrap(G("Stun/StunGrenade.fbx"), "FX_Flash", 0.13f);
        cat.stunModel = ArmoryBuild.Wrap(G("Stun/StunGrenade_s.fbx"), "FX_Stun", 0.13f) ?? cat.flashModel;
        cat.smokeModel = ArmoryBuild.Wrap(G("Smoke/SmokeGrenade.fbx"), "FX_Smoke", 0.15f);
        cat.molotovModel = Molotov();
        Log.Add($"grenades: frag models {cat.fragModels.Length}, flash {(cat.flashModel != null)}, stun {(cat.stunModel != null)}, smoke {(cat.smokeModel != null)}, molotov {(cat.molotovModel != null)}");
    }

    // a bottle of fuel with a burning rag in the neck
    static GameObject Molotov()
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var unlit = Shader.Find("Universal Render Pipeline/Unlit");
        var glass = Mat("M_Env_BottleGlass", lit, null); glass.SetColor("_BaseColor", new Color(0.16f, 0.3f, 0.14f)); glass.SetFloat("_Smoothness", 0.92f); glass.SetFloat("_Metallic", 0.1f);
        var rag = Mat("M_Env_Rag", lit, null); rag.SetColor("_BaseColor", new Color(0.62f, 0.56f, 0.46f)); rag.SetFloat("_Smoothness", 0.1f);
        var flame = Mat("M_Env_RagFlame", unlit, null); flame.SetColor("_BaseColor", new Color(4f, 1.6f, 0.35f));
        var root = new GameObject("FX_Molotov");
        try
        {
            GameObject Part(PrimitiveType t, string n, Vector3 pos, Vector3 scale, Material m, Vector3 euler = default)
            {
                var g = GameObject.CreatePrimitive(t);
                Object.DestroyImmediate(g.GetComponent<Collider>());
                g.name = n;
                g.transform.SetParent(root.transform, false);
                g.transform.localPosition = pos; g.transform.localScale = scale; g.transform.localEulerAngles = euler;
                g.GetComponent<MeshRenderer>().sharedMaterial = m;
                return g;
            }
            Part(PrimitiveType.Cylinder, "Body", new Vector3(0f, 0f, 0f), new Vector3(0.075f, 0.075f, 0.075f), glass);
            Part(PrimitiveType.Sphere, "Shoulder", new Vector3(0f, 0.075f, 0f), new Vector3(0.075f, 0.045f, 0.075f), glass);
            Part(PrimitiveType.Cylinder, "Neck", new Vector3(0f, 0.115f, 0f), new Vector3(0.028f, 0.035f, 0.028f), glass);
            Part(PrimitiveType.Cube, "Rag", new Vector3(0.006f, 0.16f, 0f), new Vector3(0.03f, 0.06f, 0.026f), rag, new Vector3(0f, 0f, 14f));
            // the ball shows in pictures (HUD icon); in play RagFlame swaps it for a real flame
            Part(PrimitiveType.Sphere, "Flame", new Vector3(0.012f, 0.2f, 0f), new Vector3(0.03f, 0.045f, 0.03f), flame).AddComponent<RagFlame>();
            var l = new GameObject("Glow").AddComponent<Light>();
            l.transform.SetParent(root.transform, false); l.transform.localPosition = new Vector3(0f, 0.21f, 0f);
            l.type = LightType.Point; l.range = 2.2f; l.intensity = 1.6f; l.color = new Color(1f, 0.55f, 0.2f); l.shadows = LightShadows.None;
            return PrefabUtility.SaveAsPrefabAsset(root, ArmoryBuild.FxDir + "/FX_Molotov.prefab");
        }
        finally { Object.DestroyImmediate(root); }
    }

    // ================================================================== water
    // Water materials made from the Simple Water Shader template (shader-graph property ids).
    const string WDeep = "Color_36218622185947c6a5ae36366d8e21d8", WShallow = "Color_93e06cd551a5449091bcde90b46765a0",
                 WDepth = "Vector1_6f56a0970372485390c6587863c2374e", WDisp = "Vector1_7273530c27a34c9f8ee5723b84f96baa",
                 WTiling = "Vector2_4351ac2be1d74054986ec5378db9d578", WNormal = "Vector1_687f54e8c371429f86b9eaab0e7dfe3e",
                 WSmooth = "Vector1_6269b1025b26473ca8bc61634f34b537", WReflect = "Boolean_d3c978b0d14a4f66be175a9b89855be0";

    const string PackWaterShader = "Assets/_Project/Shaders/PackWater.shadergraph";

    static void Water()
    {
        var tpl = AssetDatabase.LoadAssetAtPath<Material>(Store + "/IgniteCoders/Simple Water Shader/Resources/Water_mat_01.mat");
        // our copy of the pack's graph: its waves are added to each vertex's height instead of replacing it, so water
        // meshes built at their real heights (lakes, ponds, the sloping mill stream, shell holes) stay where they are
        var sh = AssetDatabase.LoadAssetAtPath<Shader>(PackWaterShader);
        if (tpl == null || sh == null || !sh.isSupported) { Log.Add("water template / shader missing or unsupported: the map keeps its own water shader"); return; }
        Make("M_Water_Sea", new Color(0.05f, 0.2f, 0.28f, 0.95f), new Color(0.25f, 0.55f, 0.58f, 0.55f), -6f, 0.12f, new Vector2(8f, 8f), 0.4f);   // UV0 = world xz / 50 on our water meshes
        Make("M_Water_Lake", new Color(0.06f, 0.18f, 0.16f, 0.95f), new Color(0.3f, 0.45f, 0.38f, 0.5f), -3f, 0.03f, new Vector2(12f, 12f), 0.25f);
        Make("M_Water_Canal", new Color(0.09f, 0.14f, 0.1f, 0.96f), new Color(0.32f, 0.38f, 0.28f, 0.6f), -1.6f, 0.015f, new Vector2(14f, 14f), 0.2f);

        void Make(string name, Color deep, Color shallow, float depth, float disp, Vector2 tiling, float normal)
        {
            string p = OutMat + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(tpl) { shader = sh }; m.CopyPropertiesFromMaterial(tpl); AssetDatabase.CreateAsset(m, p); }
            else { m.shader = sh; m.CopyPropertiesFromMaterial(tpl); }
            if (m.HasProperty(WDeep)) m.SetColor(WDeep, deep);
            if (m.HasProperty(WShallow)) m.SetColor(WShallow, shallow);
            if (m.HasProperty(WDepth)) m.SetFloat(WDepth, depth);
            if (m.HasProperty(WDisp)) m.SetFloat(WDisp, disp);
            if (m.HasProperty(WTiling)) m.SetVector(WTiling, tiling);
            if (m.HasProperty(WNormal)) m.SetFloat(WNormal, normal);
            if (m.HasProperty(WSmooth)) m.SetFloat(WSmooth, 0.92f);
            if (m.HasProperty(WReflect)) m.SetFloat(WReflect, 0f);
            // just before the other see-through things: splashes, smoke, blasts and flashes over the water draw on top of
            // it (in the same queue the water could be sorted after them and paint over them)
            if (m.HasProperty("_QueueOffset")) m.SetFloat("_QueueOffset", -10f);
            m.renderQueue = 2990;
            EditorUtility.SetDirty(m);
        }
        Log.Add("water materials: sea / lake / canal");
    }
}
