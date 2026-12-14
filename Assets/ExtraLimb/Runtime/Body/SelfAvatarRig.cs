using System;
using ExtraLimb.Tracking;
using RootMotion.FinalIK;
using UnityEngine;

namespace ExtraLimb.Body
{
    /// <summary>
    /// 参加者自身のアバター。頭と両手の入力ソース（標準は Quest の "ovr:head" など）から VRIK のターゲットを動かし、
    /// 体を解く。解いた直後に BodySolved を呼ぶので、追加肢はそこで解く（根元が1フレーム遅れない）。
    /// 一人称で頭のメッシュが視界を遮らないよう、頭の骨を小さくする。
    /// 参加者は座るので、既定で座った姿勢にする（seated、SeatedPose。2026-12-03）：腰を座り直したとき（Seat。Re-center のとき）の頭の真下に置き、
    /// 脚は膝を直角に曲げて前へ下ろし、VRIK の足踏み（locomotion）は止める。
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class SelfAvatarRig : MonoBehaviour, ITrackerProviderStatus
    {
        [SerializeField] TrackerRegistryHost registryHost;
        [SerializeField] VRIK ik;

        [Header("入力ソースのID")]
        [SerializeField] string headSourceId = "ovr:head";
        [SerializeField] string leftHandSourceId = "ovr:left_hand";
        [SerializeField] string rightHandSourceId = "ovr:right_hand";

        [Header("ターゲットのずれ（入力ソースの座標で）")]
        [Tooltip("目の位置から頭の骨までのずれ（m）")]
        [SerializeField] Vector3 headPositionOffset = new Vector3(0f, -0.09f, -0.08f);
        [Tooltip("コントローラーの位置から手首までのずれ（m）。左右で共通。素手（ハンドトラッキング）の手首は、手の入力ソースが " +
                 "HandPoseConvention.ControllerToWrist だけ前にずらしたコントローラーの姿勢にして渡すので、これと同じ値にしておく（2026-12-14）")]
        [SerializeField] Vector3 handPositionOffset = new Vector3(0f, -0.02f, -0.08f);
        [Tooltip("回転のずれを、起動時のTポーズの骨の向きから自動で求める。モデルごとの骨の軸の違いを吸収する")]
        [SerializeField] bool autoRotationOffsets = true;
        [Tooltip("自動にしないときの、頭・左手・右手の回転のずれ（度）")]
        [SerializeField] Vector3 headRotationOffset = Vector3.zero;
        [SerializeField] Vector3 leftHandRotationOffset = new Vector3(0f, 90f, 90f);
        [SerializeField] Vector3 rightHandRotationOffset = new Vector3(0f, 270f, 270f);

        [Header("一人称の見え方")]
        [SerializeField] bool hideHead = true;
        [SerializeField] float hiddenHeadScale = 1e-4f;

        [Header("座った姿勢（2026-12-03）")]
        [Tooltip("座った姿勢にする。腰を、座り直したとき（Re-center）の頭の真下（Tポーズでの頭から腰までの距離）に置き、脚は膝を直角に曲げて前へ下ろす。" +
                 "腰のトラッカーがないと、VRIK は立った体のまま座った参加者の低い頭に合わせて上体を前へ大きく曲げ、追加肢の付け根が体の前へずれる" +
                 "（実機で胸が 45° ほど前へ傾き、腰が目より 43 cm 後ろに来た）。切ると VRIK の立った姿勢（足踏み）のまま")]
        [SerializeField] bool seated = true;
        [Tooltip("座ったときに、膝を向ける点の膝からの前への距離（m。アバターの拡縮をかける）")]
        [SerializeField] float kneeHintDistance = 0.3f;

        Transform headTarget, leftHandTarget, rightHandTarget;
        Transform pelvisTarget, leftFootTarget, rightFootTarget, leftKneeHint, rightKneeHint;
        Vector3 hipsFromHead;
        Quaternion hipsRotation = Quaternion.identity;
        SeatedPose.Leg leftSeatedLeg, rightSeatedLeg;
        bool seatMeasured, hasSeat, seatedApplied;
        Vector3 seatHead;
        Quaternion seatHeading = Quaternion.identity;
        StandingSettings standing;
        TrackerRegistry registry;
        Transform headBone;
        Vector3 headBoneScale = Vector3.one;
        Quaternion headRotation, leftHandRotation, rightHandRotation;
        bool headEverTracked, headTrackedNow, warnedNoHead;
        float enabledTime;
        int preUpdateCount;

        public VRIK IK => ik;
        public Animator Animator { get; private set; }

        /// <summary>頭・両手のターゲットのうち、追跡できているものの数。</summary>
        public int TrackedTargetCount { get; private set; }

        /// <summary>座った姿勢にするか。切ると VRIK の立った姿勢（足踏み）に戻す。</summary>
        public bool Seated
        {
            get => seated;
            set => seated = value;
        }

        /// <summary>座る位置が決まっているか（最初に頭を追跡したときと、Seat() で決まる）。</summary>
        public bool HasSeat => hasSeat;

        /// <summary>座った姿勢の腰の目標（ワールド）。座る位置が決まっていなければ false。</summary>
        public bool TryGetSeatPelvis(out Pose pelvis)
        {
            pelvis = default;
            if (!hasSeat || !seatMeasured) return false;
            pelvis = SeatedPose.Pelvis(seatHead, seatHeading, hipsFromHead, hipsRotation, AvatarScale);
            return true;
        }

        /// <summary>VRIKが体を解き終えた直後（同じフレーム）。追加肢の処理はここで行う。</summary>
        public event Action BodySolved;

        public string ProviderName => "自分のアバター";

        public string StatusText
        {
            get
            {
                // 機器の状態の一覧に出す文。問題がなければ何も出さない
                if (registry == null) return "入力ソースの一覧がありません";
                // 頭の入力ソースそのものがないシーン（DesktopDev など）では何も出さない
                if (!registry.TryGet(headSourceId, out _)) return "";
                // HMD とコントローラーの追跡の状態は Quest の行に出るので、ここでは重ねて出さない
                if (preUpdateCount == 0) return "準備中";
                return "";
            }
        }

        void Reset()
        {
            // エディタで付けたときに VRIK を用意して骨を自動で割り当てる
            ik = GetComponent<VRIK>();
            if (ik == null) ik = gameObject.AddComponent<VRIK>();
            if (!ik.references.isFilled) ik.AutoDetectReferences();
        }

        void Awake()
        {
            Animator = GetComponent<Animator>();
            if (ik == null) ik = GetComponent<VRIK>();
            if (ik == null) ik = gameObject.AddComponent<VRIK>();
            if (!ik.references.isFilled) ik.AutoDetectReferences();

            headTarget = CreateTarget("SelfAvatar_HeadTarget");
            leftHandTarget = CreateTarget("SelfAvatar_LeftHandTarget");
            rightHandTarget = CreateTarget("SelfAvatar_RightHandTarget");
            ik.solver.spine.headTarget = headTarget;
            ik.solver.leftArm.target = leftHandTarget;
            ik.solver.rightArm.target = rightHandTarget;
            ik.solver.spine.positionWeight = ik.solver.spine.rotationWeight = 1f;
            ik.solver.leftArm.positionWeight = ik.solver.leftArm.rotationWeight = 1f;
            ik.solver.rightArm.positionWeight = ik.solver.rightArm.rotationWeight = 1f;

            headBone = Animator.isHuman ? Animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (headBone != null) headBoneScale = headBone.localScale;
            ComputeRotationOffsets();

            pelvisTarget = CreateTarget("SelfAvatar_SeatedPelvisTarget");
            leftFootTarget = CreateTarget("SelfAvatar_SeatedLeftFootTarget");
            rightFootTarget = CreateTarget("SelfAvatar_SeatedRightFootTarget");
            leftKneeHint = CreateTarget("SelfAvatar_SeatedLeftKneeHint");
            rightKneeHint = CreateTarget("SelfAvatar_SeatedRightKneeHint");
            standing = StandingSettings.From(ik.solver);
            MeasureSeatedBody();
        }

        // 座った姿勢に使う体の寸法を、Tポーズのうちに根元の座標（拡縮前）で覚える
        void MeasureSeatedBody()
        {
            seatMeasured = false;
            if (!Animator.isHuman) return;
            var head = Animator.GetBoneTransform(HumanBodyBones.Head);
            var hips = Animator.GetBoneTransform(HumanBodyBones.Hips);
            if (head == null || hips == null) return;
            hipsFromHead = transform.InverseTransformVector(hips.position - head.position);
            hipsRotation = Quaternion.Inverse(transform.rotation) * hips.rotation;
            if (!MeasureLeg(hips, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, out leftSeatedLeg)) return;
            if (!MeasureLeg(hips, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, out rightSeatedLeg)) return;
            seatMeasured = true;
        }

        bool MeasureLeg(Transform hips, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones foot, out SeatedPose.Leg leg)
        {
            leg = default;
            var thigh = Animator.GetBoneTransform(upper);
            var knee = Animator.GetBoneTransform(lower);
            var ankle = Animator.GetBoneTransform(foot);
            if (thigh == null || knee == null || ankle == null) return false;
            leg = new SeatedPose.Leg(
                transform.InverseTransformVector(thigh.position - hips.position),
                transform.InverseTransformVector(knee.position - thigh.position).magnitude,
                transform.InverseTransformVector(ankle.position - knee.position).magnitude,
                Quaternion.Inverse(transform.rotation) * ankle.rotation);
            return true;
        }

        float AvatarScale => Mathf.Abs(transform.lossyScale.x);

        /// <summary>
        /// 今の頭の位置と向きで座り直す：腰をその真下（Tポーズでの頭から腰まで）に置き、体の向きを頭の向き（上から見た向き）にする。
        /// 背筋を伸ばして正面を向いているときに呼ぶ（Re-center のとき。LimbSession が呼ぶ）。最初に頭を追跡したときにも自動で呼ぶ。
        /// 頭をまだ追跡したことがなければ何もせず false。
        /// </summary>
        public bool Seat()
        {
            if (!headEverTracked || headTarget == null) return false;
            seatHead = headTarget.position;
            seatHeading = SeatedPose.Heading(headTarget.rotation * Quaternion.Inverse(headRotation));
            hasSeat = true;
            return true;
        }

        /// <summary>
        /// 目（HMD）の位置と向き（ワールド）。頭の入力ソースを追跡できていればその姿勢、できていなければ頭の骨から求める
        /// （頭の骨＝目＋headPositionOffset。HMD のないシーンでは Tポーズの頭から）。リーチング課題の円はここから置く（2026-12-03）。
        /// </summary>
        public bool TryGetEyePose(out Pose eye)
        {
            if (registry != null && registry.TryGet(headSourceId, out var source) && source.TryGetPose(out eye)) return true;
            eye = default;
            if (headBone == null) return false;
            var rotation = headBone.rotation * Quaternion.Inverse(headRotation);
            eye = new Pose(headBone.position - rotation * headPositionOffset, rotation);
            return true;
        }

        // 座る位置から腰・脚のターゲットと根元を置く（VRIK が解く直前）
        void UpdateSeatedTargets()
        {
            float scale = AvatarScale;
            var pelvis = SeatedPose.Pelvis(seatHead, seatHeading, hipsFromHead, hipsRotation, scale);
            pelvisTarget.SetPositionAndRotation(pelvis.position, pelvis.rotation);
            var left = SeatedPose.LegGoalFor(pelvis, seatHeading, leftSeatedLeg, scale, kneeHintDistance);
            var right = SeatedPose.LegGoalFor(pelvis, seatHeading, rightSeatedLeg, scale, kneeHintDistance);
            leftFootTarget.SetPositionAndRotation(left.foot.position, left.foot.rotation);
            rightFootTarget.SetPositionAndRotation(right.foot.position, right.foot.rotation);
            leftKneeHint.position = left.kneeHint;
            rightKneeHint.position = right.kneeHint;
            // 足踏みをしないので VRIK は根元を動かさない。根元（足元）を腰の真下に置き、体の向きにそろえる
            transform.SetPositionAndRotation(new Vector3(pelvis.position.x, transform.position.y, pelvis.position.z), seatHeading);
        }

        // 座った姿勢の設定（腰・脚のターゲット、足踏みなし）と、立った姿勢の設定（起動時のまま）を切り替える
        void ApplySeatedSettings(bool sit)
        {
            seatedApplied = sit;
            var solver = ik.solver;
            if (!sit)
            {
                standing.ApplyTo(solver);
                return;
            }
            solver.spine.pelvisTarget = pelvisTarget;
            solver.spine.pelvisPositionWeight = 1f;
            solver.spine.pelvisRotationWeight = 1f;
            solver.spine.maxRootAngle = 180f;
            solver.plantFeet = false;
            solver.locomotion.weight = 0f;
            SetLeg(solver.leftLeg, leftFootTarget, leftKneeHint);
            SetLeg(solver.rightLeg, rightFootTarget, rightKneeHint);
        }

        static void SetLeg(IKSolverVR.Leg leg, Transform target, Transform hint)
        {
            leg.target = target;
            leg.positionWeight = 1f;
            leg.rotationWeight = 1f;
            leg.bendGoal = hint;
            leg.bendGoalWeight = 1f;
        }

        /// <summary>座らせる前の VRIK の設定（立った姿勢に戻すときに使う）。</summary>
        struct StandingSettings
        {
            Transform pelvisTarget;
            float pelvisPositionWeight, pelvisRotationWeight, maxRootAngle, locomotionWeight;
            bool plantFeet;
            LegSettings left, right;

            public static StandingSettings From(IKSolverVR solver) => new StandingSettings
            {
                pelvisTarget = solver.spine.pelvisTarget,
                pelvisPositionWeight = solver.spine.pelvisPositionWeight,
                pelvisRotationWeight = solver.spine.pelvisRotationWeight,
                maxRootAngle = solver.spine.maxRootAngle,
                locomotionWeight = solver.locomotion.weight,
                plantFeet = solver.plantFeet,
                left = LegSettings.From(solver.leftLeg),
                right = LegSettings.From(solver.rightLeg),
            };

            public void ApplyTo(IKSolverVR solver)
            {
                solver.spine.pelvisTarget = pelvisTarget;
                solver.spine.pelvisPositionWeight = pelvisPositionWeight;
                solver.spine.pelvisRotationWeight = pelvisRotationWeight;
                solver.spine.maxRootAngle = maxRootAngle;
                solver.locomotion.weight = locomotionWeight;
                solver.plantFeet = plantFeet;
                left.ApplyTo(solver.leftLeg);
                right.ApplyTo(solver.rightLeg);
            }
        }

        struct LegSettings
        {
            Transform target, bendGoal;
            float positionWeight, rotationWeight, bendGoalWeight;

            public static LegSettings From(IKSolverVR.Leg leg) => new LegSettings
            {
                target = leg.target,
                bendGoal = leg.bendGoal,
                positionWeight = leg.positionWeight,
                rotationWeight = leg.rotationWeight,
                bendGoalWeight = leg.bendGoalWeight,
            };

            public void ApplyTo(IKSolverVR.Leg leg)
            {
                leg.target = target;
                leg.bendGoal = bendGoal;
                leg.positionWeight = positionWeight;
                leg.rotationWeight = rotationWeight;
                leg.bendGoalWeight = bendGoalWeight;
            }
        }

        // 入力ソースが「正面を向いた頭」「前に向けて握ったコントローラー」のときに、
        // Tポーズの頭と手の骨の向き（アバターの根元から見た値）になる回転を求める
        void ComputeRotationOffsets()
        {
            headRotation = Quaternion.Euler(headRotationOffset);
            leftHandRotation = Quaternion.Euler(leftHandRotationOffset);
            rightHandRotation = Quaternion.Euler(rightHandRotationOffset);
            if (!autoRotationOffsets || !Animator.isHuman) return;

            var head = Animator.GetBoneTransform(HumanBodyBones.Head);
            var leftHand = Animator.GetBoneTransform(HumanBodyBones.LeftHand);
            var rightHand = Animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (head == null || leftHand == null || rightHand == null) return;

            var rootInverse = Quaternion.Inverse(transform.rotation);
            headRotation = rootInverse * head.rotation;
            leftHandRotation = HeldFromTPose(isLeft: true) * (rootInverse * leftHand.rotation);
            rightHandRotation = HeldFromTPose(isLeft: false) * (rootInverse * rightHand.rotation);
        }

        // Tポーズの手（指先が体の外、手のひらが下）を、コントローラーを前に向けて握った手（指先が前、手のひらが内側）に回す回転
        static Quaternion HeldFromTPose(bool isLeft)
        {
            var outward = isLeft ? Vector3.left : Vector3.right;
            var tPose = Quaternion.LookRotation(outward, Vector3.up);             // 指先＝外、手の甲＝上
            var held = Quaternion.LookRotation(Vector3.forward, outward);         // 指先＝前、手の甲＝外
            return held * Quaternion.Inverse(tPose);
        }

        void OnEnable()
        {
            registryHost = TrackerRegistryHost.Resolve(registryHost);
            registry = registryHost != null ? registryHost.Registry : null;
            if (registry == null) Debug.LogError("[ExtraLimb] TrackerRegistryHost がシーンにないため、アバターを動かせません");
            ik.solver.OnPreUpdate += UpdateTargets;
            ik.solver.OnPostUpdate += OnBodySolved;
            SetHeadHidden(hideHead);
            enabledTime = Time.time;
        }

        void Update()
        {
            // 再生が5秒進んでも頭を追跡できなければ、原因を探すための情報を一度だけ出す
            if (headEverTracked || warnedNoHead || Time.time - enabledTime < 5f) return;
            // 頭の入力ソースそのものがないシーン（DesktopDev など）では警告しない
            if (registry == null || !registry.TryGet(headSourceId, out _)) return;
            warnedNoHead = true;
            Debug.LogWarning($"[ExtraLimb] 自分のアバター：5秒たっても頭（{headSourceId}）を追跡できません。追跡できるまで体は動かしません");
        }

        void OnDisable()
        {
            if (ik != null)
            {
                ik.solver.OnPreUpdate -= UpdateTargets;
                ik.solver.OnPostUpdate -= OnBodySolved;
            }
            SetHeadHidden(false);
        }

        /// <summary>頭のメッシュを隠すか（一人称のときは隠す）。</summary>
        public void SetHeadHidden(bool hidden)
        {
            if (headBone != null) headBone.localScale = hidden ? Vector3.one * hiddenHeadScale : headBoneScale;
        }

        // VRIK が解く直前に、入力ソースの今の姿勢をターゲットに写す（同じフレームの値を使うため）
        void UpdateTargets()
        {
            if (registry == null) return;
            int tracked = 0;
            preUpdateCount++;
            bool headTracked = Follow(headSourceId, headTarget, headPositionOffset, headRotation);
            headTrackedNow = headTracked;
            if (headTracked) tracked++;
            if (Follow(leftHandSourceId, leftHandTarget, handPositionOffset, leftHandRotation)) tracked++;
            if (Follow(rightHandSourceId, rightHandTarget, handPositionOffset, rightHandRotation)) tracked++;
            TrackedTargetCount = tracked;

            // 頭が一度も追跡できていないうちは解かない（ターゲットが床にあると体が潰れるため）
            if (headTracked && !headEverTracked)
            {
                headEverTracked = true;
                Debug.Log($"[ExtraLimb] 自分のアバター：頭の追跡を始めました（{headSourceId}）");
            }
            ik.solver.IKPositionWeight = headEverTracked ? 1f : 0f;

            // 座った姿勢：最初に頭を追跡したときにその位置で座り、以後は Seat()（Re-center）で座り直す
            if (seated && seatMeasured && headEverTracked && !hasSeat) Seat();
            bool sit = seated && seatMeasured && hasSeat;
            if (sit != seatedApplied) ApplySeatedSettings(sit);
            if (sit) UpdateSeatedTargets();
        }

        // 追跡が切れたら、ターゲットは最後の姿勢のまま
        bool Follow(string sourceId, Transform target, Vector3 positionOffset, Quaternion rotationOffset)
        {
            if (!registry.TryGet(sourceId, out var source) || !source.TryGetPose(out var pose)) return false;
            target.SetPositionAndRotation(pose.position + pose.rotation * positionOffset, pose.rotation * rotationOffset);
            return true;
        }

        void OnBodySolved() => BodySolved?.Invoke();

        Transform CreateTarget(string targetName)
        {
            var target = new GameObject(targetName).transform;
            target.SetParent(transform.parent, false);
            target.SetPositionAndRotation(transform.position, transform.rotation);
            return target;
        }
    }
}
