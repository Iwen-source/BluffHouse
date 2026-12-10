#nullable enable

using System;
using System.Linq;
using BluffHouse.Game.Table;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BluffHouse.Tools
{
    internal static class TavernPropBuilder
    {
        internal const string AssetRoot = "Assets/_Project/Art/Props";
        internal static readonly string[] ChipVariants = { "Crimson", "Jade", "Ink" };

        internal static Transform AddChip(Transform parent, string name, Vector3 position, int stack)
        {
            Transform chip = Instantiate("Chip", name, parent, position);
            MeshRenderer renderer = chip.GetComponentInChildren<MeshRenderer>();
            renderer.sharedMaterial = Load<Material>($"Materials/M_PROP_Chip_{ChipVariants[stack]}.mat");
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            chip.localRotation = Quaternion.Euler(0f, 11f * (parent.childCount % 13), 0f);
            return chip;
        }

        internal static Transform AddGlass(Transform parent, Vector3 position) =>
            Instantiate("WhiskeyGlass", "WhiskeyGlass", parent, position);

        internal static Transform AddCandle(Transform parent, string name, Vector3 position) =>
            Instantiate("CandleHolder", name, parent, position);

        internal static RevolverView BuildRevolver(Vector3 position)
        {
            GameObject root = new GameObject("RevolverProp");
            root.transform.position = position;
            Transform pivot = new GameObject("GunPivot").transform;
            pivot.SetParent(root.transform, false);
            RevolverView view = root.AddComponent<RevolverView>();
            AttachRevolver(view, pivot);
            return view;
        }

        internal static void AttachRevolver(RevolverView view, Transform pivot)
        {
            Transform model = Instantiate("Revolver", "PROP_Revolver", pivot, Vector3.zero);
            // FBX 的美术正面为 -Z，轮盘表现以 GunPivot 的 +Z 为前方。
            model.localRotation = Quaternion.Euler(0f, 180f, 0f);
            MeshRenderer[] renderers = model.GetComponentsInChildren<MeshRenderer>();
            float bottom = renderers.Min(renderer => renderer.bounds.min.y);
            pivot.position += Vector3.up * (0.763f - bottom);

            Transform[] parts = model.GetComponentsInChildren<Transform>();
            Transform Part(string name) => parts.Single(part => part.name == name);
            view.Configure(pivot, Part("Cylinder"), Part("Hammer"), Part("Trigger"));
            EditorUtility.SetDirty(view);
        }

        private static Transform Instantiate(string asset, string name, Transform parent, Vector3 position)
        {
            GameObject prefab = Load<GameObject>($"PROP_{asset}.fbx");
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.name = name;
            instance.transform.SetLocalPositionAndRotation(position, Quaternion.identity);
            return instance.transform;
        }

        internal static T Load<T>(string relativePath) where T : Object =>
            AssetDatabase.LoadAssetAtPath<T>($"{AssetRoot}/{relativePath}") ??
            throw new InvalidOperationException($"缺少 ART-5 资源 {relativePath}");
    }
}
