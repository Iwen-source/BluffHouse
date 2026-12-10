#nullable enable

using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BluffHouse.Tests.EditMode
{
    /// <summary>验收牌桌 FBX 面数、URP 材质和筹码实例化设置。</summary>
    public sealed class TavernPropImportTests
    {
        private const string Root = "Assets/_Project/Art/Props/";

        /// <summary>通过 Unity 导入结果核对四个道具的生产面数。</summary>
        [TestCase("Revolver", 5000, 8000)]
        [TestCase("Chip", 300, 500)]
        [TestCase("WhiskeyGlass", 1, 1500)]
        [TestCase("CandleHolder", 1, 1200)]
        public void Should_MatchTriangleBudget_When_PropIsImported(string prop, int min, int max)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "PROP_" + prop + ".fbx");
            Assert.IsNotNull(model);
            MeshFilter[] parts = model.GetComponentsInChildren<MeshFilter>();
            int tris = parts.Sum(p => Enumerable.Range(0, p.sharedMesh.subMeshCount)
                .Sum(i => (int)p.sharedMesh.GetIndexCount(i) / 3));
            Assert.That(tris, Is.InRange(min, max));

            foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>())
            foreach (Material material in renderer.sharedMaterials)
            {
                Assert.AreEqual("Universal Render Pipeline/Lit", material.shader.name);
                Assert.IsNotNull(material.GetTexture("_BaseMap"));
                Assert.IsNotNull(material.GetTexture("_BumpMap"));
                Assert.IsNotNull(material.GetTexture("_OcclusionMap"));
            }
        }

        /// <summary>验收三种筹码共享几何时，各自的 URP 材质启用实例化。</summary>
        [Test]
        public void Should_EnableInstancing_When_ChipVariantsAreLoaded()
        {
            foreach (string variant in new[] { "Crimson", "Jade", "Ink" })
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(Root + "Materials/M_PROP_Chip_" + variant + ".mat");
                Assert.IsNotNull(material);
                Assert.IsTrue(material.enableInstancing, variant);
            }
        }
    }
}
