using ExtraLimb.Core;
using NUnit.Framework;
using UnityEngine;

namespace ExtraLimb.Tests.EditMode
{
    /// <summary>
    /// 膝の曲げ伸ばし（膝と足首のトラッカーの2点、2026-12-03）。座った右脚を、股関節・膝の角度から作って確かめる。
    /// 膝のトラッカーは腿のお皿の上（関節の中心より 8 cm 腿の側、6 cm 上）。
    /// </summary>
    public class KneeExtensionTests
    {
        static readonly Pose Room = new Pose(Vector3.zero, Quaternion.identity);
        static readonly Vector3 BasePosition = new Vector3(0.12f, -0.06f, 0.30f);
        const float Lever = 0.3f;
        const float ThighLength = 0.45f, ShinLength = 0.45f;

        // 部屋の中の座る位置と体の向き（部屋の軸とは合っていない）
        static readonly Vector3 Seat = new Vector3(0.6f, 0f, -0.4f);
        static readonly Quaternion Heading = Quaternion.AngleAxis(120f, Vector3.up);
        static readonly Vector3 Hip = new Vector3(0.1f, 0.5f, 0f);

        // トラッカーの付け方（向き）は人や日で変わる
        static readonly Quaternion KneeMounting = Quaternion.Euler(-80f, 15f, 5f);
        static readonly Quaternion AnkleMounting = Quaternion.Euler(10f, -30f, 70f);

        /// <summary>膝の「曲げ伸ばしで前後」の型（02_KneeBend）。</summary>
        static AxisMapping KneeBend => new AxisMapping(
            new ChannelAssignment(InputChannel.MoveRight),
            new ChannelAssignment(InputChannel.MoveUp),
            new ChannelAssignment(InputChannel.ExtendKnee), Lever);

        /// <summary>
        /// 右脚の膝と足首のトラッカーの姿勢（部屋の座標）。hipFlex＝膝を持ち上げる角度、kneeExtend＝座った姿勢（膝 90°）から膝を伸ばした角度、
        /// abduct＝膝を外（右）へ開く角度（度）。
        /// </summary>
        static void Leg(float hipFlex, float kneeExtend, float abduct, out Pose knee, out Pose ankle)
        {
            var right = Vector3.right;
            var thigh = Quaternion.AngleAxis(abduct, Vector3.up) * Quaternion.AngleAxis(-hipFlex, right);
            var joint = Hip + thigh * new Vector3(0f, 0f, ThighLength);
            var tracker = Hip + thigh * new Vector3(0f, 0.06f, ThighLength - 0.08f);
            var shin = thigh * Quaternion.AngleAxis(-kneeExtend, right);
            var anklePoint = joint + shin * new Vector3(0f, -ShinLength, 0f);
            knee = new Pose(Seat + Heading * tracker, Heading * thigh * KneeMounting);
            ankle = new Pose(Seat + Heading * anklePoint, Heading * shin * AnkleMounting);
        }

        static LimbControlPipeline CreatePipeline(bool filter = false)
        {
            var config = new LimbRuntimeConfig { positionGain = 2f, axisMapping = KneeBend };
            config.filter.enabled = filter;
            var pipeline = new LimbControlPipeline(config);
            pipeline.SetBasePosition(BasePosition);
            return pipeline;
        }

        static LimbControlPipeline Recentered()
        {
            var pipeline = CreatePipeline();
            Leg(0f, 0f, 0f, out var knee, out var ankle);
            pipeline.Recenter(Room, knee, ankle);
            Assert.That(pipeline.BodyFrame.TrySetForward(Heading * Vector3.forward, 0.01f), Is.True);
            return pipeline;
        }

        static void Step(LimbControlPipeline pipeline, float hipFlex, float kneeExtend, float abduct = 0f)
        {
            Leg(hipFlex, kneeExtend, abduct, out var knee, out var ankle);
            pipeline.Step(Room, knee, 1f / 90f, ankle);
        }

        [Test]
        public void LastInput_AfterForwardChange_MatchesMeasuringAgain()
        {
            // 可動域で先に伸ばした脚の値を、後で決まった前の向きで求め直す（2026-12-14）：前の向きを変えた後にもう一度測った値と同じ
            var pipeline = Recentered();
            Step(pipeline, 10f, 70f, 15f);
            var input = pipeline.LastInput;
            var before = pipeline.LastChannels;
            var same = pipeline.ToChannels(input);
            TestMath.AreClose(before.translation, same.translation);
            TestMath.AreClose(before.rotation, same.rotation);
            Assert.That(same.kneeExtension, Is.EqualTo(before.kneeExtension).Within(1e-5f));

            Assert.That(pipeline.BodyFrame.TrySetForward(Heading * Quaternion.AngleAxis(15f, Vector3.up) * Vector3.forward, 0.01f), Is.True);
            var again = pipeline.ToChannels(input);
            Step(pipeline, 10f, 70f, 15f);
            var measured = pipeline.LastChannels;
            TestMath.AreClose(measured.translation, again.translation);
            TestMath.AreClose(measured.rotation, again.rotation);
            Assert.That(again.kneeExtension, Is.EqualTo(measured.kneeExtension).Within(1e-4f));
            Assert.That(Vector3.Distance(before.translation, again.translation), Is.GreaterThan(0.005f), "前の向きを変えたので値も変わる");
        }

        [Test]
        public void ExtendingKnee_MovesHandForwardOnly()
        {
            var pipeline = Recentered();
            Step(pipeline, 0f, 80f);

            float degrees = pipeline.LastChannels.kneeExtension * Mathf.Rad2Deg;
            // トラッカーが関節の中心より腿の側にあるので、膝の角度の変化より少し小さい
            Assert.That(degrees, Is.InRange(60f, 80f));
            var u = pipeline.LastDisplacement;
            Assert.That(u.x, Is.EqualTo(0f).Within(1e-4f), "腿は動かないので左右は 0");
            Assert.That(u.y, Is.EqualTo(0f).Within(1e-4f), "膝を伸ばしても上下には動かない");
            Assert.That(u.z, Is.EqualTo(pipeline.LastChannels.kneeExtension * Lever).Within(1e-5f), "伸ばすと奥");
            Assert.That(u.z, Is.GreaterThan(0.3f));
        }

        [Test]
        public void BendingKnee_MovesHandBack()
        {
            var pipeline = Recentered();
            Step(pipeline, 0f, -20f);
            Assert.That(pipeline.LastChannels.kneeExtension * Mathf.Rad2Deg, Is.InRange(-20f, -12f));
            Assert.That(pipeline.LastDisplacement.z, Is.LessThan(0f), "曲げると手前");
        }

        [Test]
        public void RaisingKnee_MovesHandUpWithoutForward()
        {
            // 膝の角度を変えずに持ち上げる：腿の回転の分を差し引くので、曲げ伸ばしは 0
            var pipeline = Recentered();
            Step(pipeline, 30f, 0f);
            Assert.That(pipeline.LastChannels.kneeExtension * Mathf.Rad2Deg, Is.EqualTo(0f).Within(0.01f));
            Assert.That(pipeline.LastDisplacement.y, Is.GreaterThan(0.15f));
            Assert.That(pipeline.LastDisplacement.z, Is.EqualTo(0f).Within(1e-4f));

            // 持ち上げたまま伸ばすと、伸ばした分だけ奥へ
            Step(pipeline, 30f, 40f);
            Assert.That(pipeline.LastChannels.kneeExtension * Mathf.Rad2Deg, Is.InRange(30f, 40f));
        }

        [Test]
        public void OpeningKneeSideways_MovesHandRightWithoutForward()
        {
            var pipeline = Recentered();
            Step(pipeline, 0f, 0f, abduct: 45f);
            Assert.That(pipeline.LastChannels.kneeExtension * Mathf.Rad2Deg, Is.EqualTo(0f).Within(0.01f));
            Assert.That(pipeline.LastDisplacement.x, Is.GreaterThan(0.1f));

            // 開いたまま伸ばしても、曲げ伸ばしとして測れる
            Step(pipeline, 0f, 60f, abduct: 45f);
            Assert.That(pipeline.LastChannels.kneeExtension * Mathf.Rad2Deg, Is.InRange(40f, 60f));
        }

        [Test]
        public void WithoutAnkle_KneeExtensionIsZero()
        {
            var pipeline = CreatePipeline();
            Leg(0f, 0f, 0f, out var knee, out _);
            pipeline.Recenter(Room, knee);
            Assert.That(pipeline.KneeExtension.HasNeutral, Is.False);

            Leg(0f, 80f, 0f, out knee, out var ankle);
            pipeline.Step(Room, knee, 1f / 90f, ankle);
            Assert.That(pipeline.LastChannels.kneeExtension, Is.EqualTo(0f), "Re-center 時のすねの線がなければ測らない");
        }

        [Test]
        public void Recenter_ZeroesKneeExtension()
        {
            var pipeline = Recentered();
            Step(pipeline, 0f, 50f);
            Leg(0f, 50f, 0f, out var knee, out var ankle);
            pipeline.Recenter(Room, knee, ankle);
            pipeline.Step(Room, knee, 1f / 90f, ankle);
            Assert.That(pipeline.LastChannels.kneeExtension, Is.EqualTo(0f).Within(1e-5f));
        }

        [Test]
        public void Filter_FollowsSteadyExtension()
        {
            var pipeline = CreatePipeline(filter: true);
            Leg(0f, 0f, 0f, out var knee, out var ankle);
            pipeline.Recenter(Room, knee, ankle);
            pipeline.BodyFrame.TrySetForward(Heading * Vector3.forward, 0.01f);
            Leg(0f, 60f, 0f, out knee, out ankle);
            for (int i = 0; i < 300; i++) pipeline.Step(Room, knee, 1f / 90f, ankle);
            var unfiltered = Recentered();
            Step(unfiltered, 0f, 60f);
            Assert.That(pipeline.LastChannels.kneeExtension, Is.EqualTo(unfiltered.LastChannels.kneeExtension).Within(1e-3f));
        }

        [Test]
        public void Extension_IsSagittalAngleDifference()
        {
            // 真下から前へ 90°、後ろへの振りは負、±π をまたいでも差は最短の向き
            Assert.That(KneeExtensionEstimator.Extension(Vector3.down, Vector3.forward), Is.EqualTo(Mathf.PI / 2f).Within(1e-5f));
            Assert.That(KneeExtensionEstimator.Extension(Vector3.down, Vector3.back), Is.EqualTo(-Mathf.PI / 2f).Within(1e-5f));
            var behindUp = new Vector3(0f, 1f, -0.1f);
            var frontUp = new Vector3(0f, 1f, 0.1f);
            Assert.That(KneeExtensionEstimator.Extension(behindUp, frontUp), Is.EqualTo(-2f * Mathf.Atan2(0.1f, 1f)).Within(1e-4f));
        }

        [Test]
        public void Mapping_IsSameOnLeftAndNeedsAnkle()
        {
            var mirrored = KneeBend.Mirrored();
            Assert.That(mirrored.forward.channel, Is.EqualTo(InputChannel.ExtendKnee));
            Assert.That(mirrored.forward.scale, Is.EqualTo(1f), "膝を伸ばす→奥は左でも同じ");
            Assert.That(mirrored.right.scale, Is.EqualTo(1f));
            Assert.That(KneeBend.NeedsAnkle, Is.True);
            Assert.That(AxisMapping.Identity.NeedsAnkle, Is.False);
            Assert.That(InputChannel.ExtendKnee.IsRotation(), Is.True, "角度なので、てこの長さで長さに直す");
            Assert.That(InputChannelInfo.Describe(InputChannel.ExtendKnee, -1f), Is.EqualTo("膝を曲げる"));
            Assert.That(BodySites.AnkleBelow(BodySite.LeftKnee), Is.EqualTo(BodySite.LeftAnkle));
            Assert.That(BodySites.AnkleBelow(BodySite.RightShoulder), Is.EqualTo(BodySite.Unknown));
        }
    }
}
