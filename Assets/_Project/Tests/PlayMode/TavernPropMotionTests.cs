#nullable enable

using System.Collections;
using System.Linq;
using BluffHouse.Game.Table;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>验证牌桌使用的正式 FBX 轴心实际参与转轮与击发演出。</summary>
    public sealed class TavernPropMotionTests
    {
        /// <summary>通过牌桌运行入口验证转轮、击锤与扳机独立转动并恢复静置姿态。</summary>
        [UnityTest]
        public IEnumerator Should_AnimateImportedPivots_When_RevolverSpinsAndFires()
        {
            yield return SceneManager.LoadSceneAsync("Table", LoadSceneMode.Single);
            RevolverView view = Object.FindFirstObjectByType<RevolverView>();
            Assert.IsNotNull(view);
            Transform[] transforms = view.GetComponentsInChildren<Transform>();
            Transform gun = transforms.Single(t => t.name == "GunPivot");
            Transform cylinder = transforms.Single(t => t.name == "Cylinder");
            Transform hammer = transforms.Single(t => t.name == "Hammer");
            Transform trigger = transforms.Single(t => t.name == "Trigger");
            Quaternion cylinderRest = cylinder.localRotation;
            Quaternion hammerRest = hammer.localRotation;
            Quaternion triggerRest = trigger.localRotation;
            Vector3 cylinderOrigin = cylinder.localPosition;
            Vector3 rest = gun.position;

            float turn = 0f;
            IEnumerator spin = view.CoAimAndSpin(new Vector3(0f, .48f, 1.12f), .42f);
            while (spin.MoveNext())
            {
                turn = Mathf.Max(turn, Quaternion.Angle(cylinderRest, cylinder.localRotation));
                Assert.AreEqual(cylinderOrigin, cylinder.localPosition);
                yield return spin.Current;
            }

            Assert.Greater(turn, 10f);
            Assert.Greater(gun.position.y, rest.y);
            float hammerMotion = 0f, triggerMotion = 0f;
            IEnumerator fire = view.CoFireFeedback(lethal: false);
            while (fire.MoveNext())
            {
                hammerMotion = Mathf.Max(hammerMotion, Quaternion.Angle(hammerRest, hammer.localRotation));
                triggerMotion = Mathf.Max(triggerMotion, Quaternion.Angle(triggerRest, trigger.localRotation));
                yield return fire.Current;
            }

            Assert.Greater(hammerMotion, 3f);
            Assert.Greater(triggerMotion, 3f);
            Assert.AreEqual(hammerRest, hammer.localRotation);
            Assert.AreEqual(triggerRest, trigger.localRotation);
            Assert.AreEqual(rest, gun.position);
        }
    }
}
