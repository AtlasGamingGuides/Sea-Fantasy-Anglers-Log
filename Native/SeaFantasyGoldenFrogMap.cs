using System;
using System.Reflection;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using BepInEx;
using UnityEngine;

namespace SeaFantasyGoldenFrogMap {
    [BepInPlugin("local.seafantasy.goldenfrogmap", "Sea Fantasy Goldenfrog Map", "1.0.0")]
    public sealed class GoldenFrogMapPlugin : BaseUnityPlugin {
        const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const int FrogCount = 21;
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        Type mapType;
        Component map, current;
        GameObject[] pins;
        bool[] initial;
        bool enabledPins = true, wasDown;
        float nextScan, nextError;
        int lastMissing = -1;
        void Awake() {
            try {
                using(var sha=SHA256.Create()) using(var dll=File.OpenRead(Path.Combine(Application.dataPath,"Managed","Assembly-CSharp.dll"))) {
                    string hash=BitConverter.ToString(sha.ComputeHash(dll)).Replace("-","").ToLowerInvariant();
                    if(hash!="b33dd202663f05141738b400e062614aba0defd908a47311b5b76a5d167a80df") throw new InvalidOperationException("Game build changed; Goldenfrog map disabled until verified.");
                }
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) {
                    mapType = asm.GetType("MapWindow", false);
                    if (mapType != null && asm.GetName().Name == "Assembly-CSharp") break;
                    mapType = null;
                }
                if (mapType == null) mapType = Assembly.Load("Assembly-CSharp").GetType("MapWindow", true);
                enabledPins = Config.Bind("Map", "ShowMissingGoldenfrogs", true,
                    "Show every uncollected Goldenfrog on the original world map. F11 toggles for this session.").Value;
                Logger.LogInfo("Goldenfrog map ready; F11 toggles missing pins.");
            } catch (Exception ex) { mapType = null; Logger.LogWarning(ex); }
        }
        static object Read(object target, string field) {
            if (target == null) throw new InvalidOperationException("Missing map context");
            var f = target.GetType().GetField(field, Fields);
            if (f == null) throw new MissingFieldException(target.GetType().Name, field);
            return f.GetValue(target);
        }
        static bool Flag(object value) {
            if (value is bool) return (bool)value;
            if (value == null) throw new InvalidOperationException("Missing frog flag");
            Type type = value.GetType();
            foreach (var m in type.GetMethods(BindingFlags.Public | BindingFlags.Static)) {
                var ps = m.GetParameters();
                if (m.Name == "op_Implicit" && m.ReturnType == typeof(bool) &&
                    ps.Length == 1 && ps[0].ParameterType == type)
                    return (bool)m.Invoke(null, new object[] { value });
            }
            throw new InvalidOperationException("Unrecognized flag type: " + type.Name);
        }
        static bool[] Wanted(Array flags) {
            if (flags == null || flags.Length < FrogCount) throw new InvalidOperationException("Incomplete frog flags");
            bool[] result = new bool[FrogCount];
            for (int i = 0; i < FrogCount; ++i) result[i] = !Flag(flags.GetValue(i));
            return result;
        }
        void Restore() {
            if (pins != null && initial != null)
                for (int i = 0; i < initial.Length; i++)
                    if (pins[i] && pins[i].activeSelf != initial[i]) pins[i].SetActive(initial[i]);
            pins = null; initial = null; current = null; lastMissing = -1;
        }
        void LateUpdate() {
            if (mapType == null) return;
            try {
                bool down = (GetAsyncKeyState(0x7A) & 0x8000) != 0; // F11
                if (Application.isFocused && down && !wasDown) {
                    enabledPins = !enabledPins;
                    if (!enabledPins) Restore();
                    Logger.LogInfo("Goldenfrog map " + (enabledPins ? "enabled" : "disabled"));
                    nextScan = 0;
                }
                wasDown = down;
                if (!enabledPins) return;
                float now = Time.realtimeSinceStartup;
                if (now < nextScan) return;
                nextScan = now + .20f;
                if (!map || !map.gameObject.activeInHierarchy)
                    map = UnityEngine.Object.FindObjectOfType(mapType) as Component;
                if (!map || !map.gameObject.activeInHierarchy) { Restore(); return; }
                object ui = Read(map, "m_UIManager");
                // Use normal world map only, never dungeon, Demon World or teleport chooser.
                if (!Flag(Read(ui, "m_WinMapOpen")) || Flag(Read(map, "m_Warp")) ||
                    Convert.ToInt32(Read(map, "m_MapID")) != 0) { Restore(); return; }
                GameObject parent = Read(map, "m_FrogPin") as GameObject;
                if (!parent || !parent.activeInHierarchy) { Restore(); return; }
                // This is the exact reordered array used by Mei-Mei's fortune function,
                // not the raw save array (whose order is different).
                var getter = ui.GetType().GetMethod("PUB_GetOugonFrogData", Fields, null, Type.EmptyTypes, null);
                if (getter == null) throw new MissingMethodException("PUB_GetOugonFrogData");
                bool[] want = Wanted(getter.Invoke(ui, null) as Array);
                var native = Read(map, "m_GoldenFrogPins") as GameObject[];
                if (native == null || native.Length < FrogCount)
                    throw new InvalidOperationException("Map pins unavailable");
                for (int i = 0; i < FrogCount; i++)
                    if (!native[i]) throw new InvalidOperationException("Missing native pin " + i);
                if (current != map || pins != native) {
                    Restore();
                    current = map; pins = native;
                    initial = new bool[FrogCount];
                    for (int i = 0; i < FrogCount; i++) initial[i] = pins[i].activeSelf;
                }
                int missing = 0;
                for (int i = 0; i < FrogCount; i++) {
                    if (want[i]) missing++;
                    if (pins[i].activeSelf != want[i]) pins[i].SetActive(want[i]);
                }
                if (missing != lastMissing) {
                    lastMissing = missing;
                    Logger.LogInfo("Goldenfrog map: " + missing + " missing / " + FrogCount);
                }
            } catch (Exception ex) {
                Restore();
                float now = Time.realtimeSinceStartup;
                if (now >= nextError) { nextError = now + 10; Logger.LogWarning("Goldenfrog map paused: " + ex); }
            }
        }
        void OnDisable() { Restore(); }
        void OnDestroy() { Restore(); }
    }
}
