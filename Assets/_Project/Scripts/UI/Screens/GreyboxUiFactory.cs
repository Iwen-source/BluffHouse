#nullable enable

using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>灰盒 UI 文本键解析与纯色 uGUI 控件构建工具（无美术资源依赖）。</summary>
    public static class GreyboxUiFactory
    {
        private static readonly Dictionary<string, string> KeyTable = new Dictionary<string, string>
        {
            { "ui.title", "BLUFFHOUSE" },
            { "ui.menu.host", "HOST_ROOM" },
            { "ui.menu.host_ai", "SOLO_VS_3AI" },
            { "ui.menu.join", "JOIN_ROOM" },
            { "ui.menu.quit", "QUIT" },
            { "ui.lobby.title", "LOBBY" },
            { "ui.lobby.ready", "READY" },
            { "ui.lobby.unready", "CANCEL_READY" },
            { "ui.lobby.start", "START_MATCH" },
            { "ui.lobby.add_bot", "ADD_AI" },
            { "ui.lobby.invite", "INVITE_FRIEND" },
            { "ui.lobby.leave", "LEAVE" },
            { "ui.table.play", "PLAY_SELECTED" },
            { "ui.table.challenge", "LIAR!" },
            { "ui.table.pass", "PASS" },
            { "ui.result.title", "MATCH_RESULT" },
            { "ui.result.again", "PLAY_AGAIN" },
            { "ui.result.lobby", "BACK_TO_LOBBY" },
            { "ui.mode.direct_ip", "DIRECT_IP_MODE (127.0.0.1:7777)" },
            { "ui.mode.steam", "STEAM_P2P_MODE" },
            { "ui.steam.room_full", "ROOM_FULL" },
            { "ui.steam.match_in_progress", "MATCH_IN_PROGRESS" },
            { "ui.steam.host_left", "HOST_LEFT" },
            { "ui.steam.create_failed", "STEAM_CREATE_FAILED" },
            { "ui.steam.join_failed", "STEAM_JOIN_FAILED" }
        };

        /// <summary>按本地化键获取显示文本（M5 接入 Unity Localization 表后替换实现）。</summary>
        public static string TextOf(string key)
        {
            return KeyTable.TryGetValue(key, out string? value) ? value : key;
        }

        /// <summary>创建铺满父节点的纯色面板。</summary>
        public static RectTransform CreatePanel(Transform parent, string name, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            go.GetComponent<Image>().color = color;
            return rt;
        }

        /// <summary>创建 TextMeshPro 文本组件。</summary>
        public static TextMeshProUGUI CreateLabel(
            Transform parent,
            string name,
            string text,
            float fontSize,
            TextAlignmentOptions align,
            Vector2 anchoredPos,
            Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.anchoredPosition = anchoredPos;

            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = align;
            tmp.color = Color.white;
            return tmp;
        }

        /// <summary>创建纯色 uGUI 按钮及内置 TMP 标签。</summary>
        public static Button CreateButton(
            Transform parent,
            string name,
            string labelText,
            Vector2 anchoredPos,
            Vector2 size,
            Color bgColor,
            Action onClick)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.anchoredPosition = anchoredPos;
            go.GetComponent<Image>().color = bgColor;

            Button btn = go.GetComponent<Button>();
            btn.onClick.AddListener(() => onClick());

            TextMeshProUGUI label = CreateLabel(go.transform, "Label", labelText, 22f, TextAlignmentOptions.Center, Vector2.zero, size);
            RectTransform lrt = label.rectTransform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = Vector2.zero;
            return btn;
        }

        /// <summary>创建纯色 TMP 输入框。</summary>
        public static TMP_InputField CreateInputField(
            Transform parent,
            string name,
            string defaultValue,
            Vector2 anchoredPos,
            Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.anchoredPosition = anchoredPos;
            go.GetComponent<Image>().color = new Color(0.18f, 0.18f, 0.22f, 1f);

            GameObject area = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            area.transform.SetParent(go.transform, false);
            RectTransform areaRt = area.GetComponent<RectTransform>();
            areaRt.anchorMin = Vector2.zero;
            areaRt.anchorMax = Vector2.one;
            areaRt.offsetMin = new Vector2(10f, 4f);
            areaRt.offsetMax = new Vector2(-10f, -4f);

            TextMeshProUGUI textComp = CreateLabel(area.transform, "Text", string.Empty, 20f, TextAlignmentOptions.MidlineLeft, Vector2.zero, size);
            textComp.rectTransform.anchorMin = Vector2.zero;
            textComp.rectTransform.anchorMax = Vector2.one;
            textComp.rectTransform.offsetMin = Vector2.zero;
            textComp.rectTransform.offsetMax = Vector2.zero;

            TMP_InputField input = go.GetComponent<TMP_InputField>();
            input.textViewport = areaRt;
            input.textComponent = textComp;
            input.text = defaultValue;
            return input;
        }
    }
}
