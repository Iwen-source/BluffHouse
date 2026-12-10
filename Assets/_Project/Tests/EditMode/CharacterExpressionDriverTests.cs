#nullable enable

using BluffHouse.Game.Art;
using NUnit.Framework;
using UnityEngine;

namespace BluffHouse.Tests.EditMode
{
    /// <summary>验证外部输入到蒙皮形态键的映射和权重边界。</summary>
    public sealed class CharacterExpressionDriverTests
    {
        private GameObject _character = null!;
        private Mesh _mesh = null!;
        private SkinnedMeshRenderer _face = null!;
        private CharacterExpressionDriver _driver = null!;

        /// <summary>建立独立的八形态键网格供驱动测试。</summary>
        [SetUp]
        public void SetUp()
        {
            _character = new GameObject("ExpressionTest");
            _face = _character.AddComponent<SkinnedMeshRenderer>();
            _mesh = new Mesh { vertices = new[] { Vector3.zero } };
            foreach (string name in new[] { "SK_Blink_L", "SK_Blink_R", "SK_BrowRaise_L", "SK_BrowRaise_R",
                         "SK_Smile", "SK_Viseme_AA", "SK_Viseme_EE", "SK_Viseme_OO" })
            {
                _mesh.AddBlendShapeFrame("Face." + name, 100f, new[] { Vector3.up }, null, null);
            }
            _face.sharedMesh = _mesh;
            _driver = _character.AddComponent<CharacterExpressionDriver>();
            _driver.Bind(_face);
        }

        /// <summary>清理测试创建的对象与网格。</summary>
        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_character);
            Object.DestroyImmediate(_mesh);
        }

        /// <summary>验证两眼独立与非法输入钳制。</summary>
        [Test]
        public void Should_ClampBothEyes_When_BlinkInputsAreOutOfRange()
        {
            _driver.SetBlink(-1f, float.PositiveInfinity);
            Assert.That(_face.GetBlendShapeWeight(0), Is.EqualTo(0f));
            Assert.That(_face.GetBlendShapeWeight(1), Is.EqualTo(100f));
        }

        /// <summary>验证眉毛与微笑输出可独立设置。</summary>
        [Test]
        public void Should_SeparateBrowAndSmileWeights_When_ExpressionsAreDriven()
        {
            _driver.SetBrows(0.37f, 2f);
            _driver.SetSmile(float.NaN);
            Assert.That(_face.GetBlendShapeWeight(2), Is.EqualTo(37f).Within(.001f));
            Assert.That(_face.GetBlendShapeWeight(3), Is.EqualTo(100f));
            Assert.That(_face.GetBlendShapeWeight(4), Is.EqualTo(0f));
        }

        /// <summary>验证三个口型映射到各自的 0 到 100 权重。</summary>
        [Test]
        public void Should_WriteIndependentMouthWeights_When_VisemesAreSet()
        {
            _driver.SetVisemes(2f, -.5f, .6f);
            Assert.That(_face.GetBlendShapeWeight(5), Is.EqualTo(100f));
            Assert.That(_face.GetBlendShapeWeight(6), Is.EqualTo(0f));
            Assert.That(_face.GetBlendShapeWeight(7), Is.EqualTo(60f).Within(.001f));
        }

        /// <summary>验证眨眼平滑合拢再睁开，始终在有效区间内。</summary>
        [Test]
        public void Should_ReturnSmoothClosedAndOpenStates_When_SamplingTheBlinkCurve()
        {
            Assert.That(CharacterExpressionDriver.BlinkAmount(-1f), Is.Zero);
            Assert.That(CharacterExpressionDriver.BlinkAmount(.19f), Is.EqualTo(.5f).Within(.001f));
            Assert.That(CharacterExpressionDriver.BlinkAmount(.38f), Is.EqualTo(1f));
            Assert.That(CharacterExpressionDriver.BlinkAmount(.69f), Is.EqualTo(.5f).Within(.001f));
            Assert.That(CharacterExpressionDriver.BlinkAmount(2f), Is.Zero);
            _driver.SetBlink(1f, 1f);
            _driver.SetAutomaticBlink(false);
            Assert.That(_face.GetBlendShapeWeight(0), Is.Zero);
            Assert.That(_face.GetBlendShapeWeight(1), Is.Zero);
        }
    }
}
