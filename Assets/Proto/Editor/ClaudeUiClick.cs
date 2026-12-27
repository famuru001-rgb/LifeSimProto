using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace LifeSimProto
{
    /// <summary>
    /// 確認用（2026-12-27 本体）：ゲーム画面のボタンを、パソコンのマウスを動かさずに押す。命令 uiclick x y（画面の欄の座標：高さ1080）・uikey f7。
    /// </summary>
    public static class ClaudeUiClick
    {
        public static string Click(LoungeWorld w, float x, float y)
        {
            var m = typeof(EditorGUIUtility).GetMethod("QueueGameViewInputEvent", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (m == null) return "この版のUnityでは使えない";
            float s = Mathf.Max(0.55f, w.mainCamera.pixelHeight / 1080f);
            var p = new Vector2(x * s, y * s);
            m.Invoke(null, new object[] { new Event { type = EventType.MouseMove, mousePosition = p } });
            m.Invoke(null, new object[] { new Event { type = EventType.MouseDown, mousePosition = p, button = 0, clickCount = 1 } });
            m.Invoke(null, new object[] { new Event { type = EventType.MouseUp, mousePosition = p, button = 0, clickCount = 1 } });
            return "押した " + x + "," + y;
        }

        public static string Press(string key)
        {
            Key k;
            if (Keyboard.current == null || !System.Enum.TryParse(key, true, out k)) return "そのキーがない";
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(k));
            double t = EditorApplication.timeSinceStartup + 0.15;
            EditorApplication.CallbackFunction up = null;
            up = () => { if (EditorApplication.timeSinceStartup < t) return; EditorApplication.update -= up; InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState()); };
            EditorApplication.update += up;
            return "キー " + k;
        }
    }
}
