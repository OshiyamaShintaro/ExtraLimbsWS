using ExtraLimb.Core;
using NUnit.Framework;
using UnityEngine;

namespace ExtraLimb.Tests.EditMode
{
    /// <summary>追加肢の根元の向きを水平にそろえる（2026-12-03）。</summary>
    public class FrameLevelingTests
    {
        static readonly Quaternion Yaw = Quaternion.AngleAxis(30f, Vector3.up);

        [Test]
        public void KeepsHeading_DropsPitchAndRoll()
        {
            foreach (var tilt in new[]
            {
                Quaternion.identity,
                Quaternion.AngleAxis(20f, Vector3.right), // 前かがみ
                Quaternion.AngleAxis(-15f, Vector3.right), // 反る
                Quaternion.AngleAxis(80f, Vector3.right), // 頭：真下に近い所を見る
                Quaternion.AngleAxis(90f, Vector3.right), // 真下（骨の右から向きを決める）
                Quaternion.AngleAxis(25f, Vector3.forward), // 首をかしげる
                Quaternion.AngleAxis(60f, Vector3.right) * Quaternion.AngleAxis(30f, Vector3.forward),
            })
            {
                var level = FrameLeveling.Level(Yaw * tilt, Vector3.up);
                TestMath.AreClose(Yaw, level, 0.05f, tilt.eulerAngles.ToString());
                Assert.That(FrameLeveling.Tilt(level, Vector3.up), Is.LessThan(0.01f));
            }
        }

        [Test]
        public void UpInput_StaysVertical_WhenChestLeansForward()
        {
            // 胸が前へ 15° 傾いても、手先の「上へ 10 cm」は真上へ 10 cm（水平にそろえないと前へ 2.6 cm ずれる）
            var chest = Yaw * Quaternion.AngleAxis(15f, Vector3.right);
            var up = new Vector3(0f, 0.1f, 0f);
            TestMath.AreClose(up, FrameLeveling.Level(chest, Vector3.up) * up);
            var tilted = chest * up;
            Assert.That(Vector3.ProjectOnPlane(tilted, Vector3.up).magnitude, Is.EqualTo(0.1f * Mathf.Sin(15f * Mathf.Deg2Rad)).Within(1e-4f));
        }
    }
}
