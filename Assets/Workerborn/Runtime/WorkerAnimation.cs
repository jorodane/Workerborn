using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Workerborn
{
    public sealed partial class WorkerAnimation : MonoBehaviour
    {
        internal const float JumpSeconds = .55f;
        private const int Work = 2;
        private const int WorkBegin = 6;
        private const int WorkFinish = 7;
        private const int SitBegin = 8;
        private const int SitFinish = 9;
        private const int GestureInput = 10;
        private const int RideInput = 11;
        private const int RestInput = 12;
        private const int TurnInput = 13;
        private const int HighStepInput = 14;
        private const int CarryLayer = 1;
        private const int MealLayer = 2;
        private const int ConversationLayer = 3;
        private const int InteractionLayer = 4;
        private const int SupportLayer = 5;
        private const double SitSpeed = .85d;
        [SerializeField] private AnimationClip groundSit;
        [SerializeField] private AnimationClip groundSitBegin;
        [SerializeField] private AnimationClip groundSitFinish;
        [SerializeField] private AnimationClip seatSit;
        [SerializeField] private AnimationClip seatSitBegin;
        [SerializeField] private AnimationClip seatSitFinish;
        [SerializeField] private AnimationClip jump;
        [SerializeField] private AnimationClip gatherSuccess;
        [SerializeField] private AnimationClip gatherFailure;
        [SerializeField] private AnimationClip turnLeft;
        [SerializeField] private AnimationClip turnRight;
        private Animator rig;
        internal Animator BoundAnimator => graph.IsValid() ? animationOutput.GetTarget() : null;
        private CharacterDeformation deformation;
        private HarvestWorker footingWorker;
        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private AnimationPlayableOutput animationOutput;
        private AnimationLayerMixerPlayable upperBodyLayers;
        private AnimationClipPlayable carryPose, eatingPose, conversationPose;
        private AnimationScriptPlayable mountFootPose;
        private AvatarMask carryMask, eatingMask, conversationMask, listeningMask;
        private AnimationClip timberToss, eatingClip;
        private ItemDefinition shownFood;
        private GameObject foodInHand;
        private bool humanoid, carrying;
        private bool showingConversationGesture;
        private readonly AnimationClipPlayable[] clips = new AnimationClipPlayable[HighStepInput + 1];
        private readonly float[] lengths = new float[HighStepInput + 1];
        private readonly float[] weights = new float[HighStepInput + 1];
        internal float StandingTurnAngle { get; private set; }
        internal float StandingTurnProgress { get; private set; }
        internal WorkerRestPose RestPose { get; private set; }
        private float restStartedAt, restDuration;
        internal float RestProgress => RestPose == WorkerRestPose.None ? 0f :
            Mathf.Clamp01((Time.unscaledTime - restStartedAt) / restDuration);
        internal float RestSecondsRemaining => restDuration * (1f - RestProgress);
        private bool riding;
        private AnimationClip fallbackWork;
        private ToolGrip workGrip;
        private CharacterActor character;
        internal CharacterEquipmentVisuals ReplicaEquipment { private get; set; }
        private int workInput = Work;
        private int sitInput = -1;
        private float workDuration, beginDuration, finishDuration, sampledWorkTime;
        internal float CastPhase => workGrip == ToolGrip.Rod && beginDuration > 0f
            ? Mathf.Clamp01(sampledWorkTime / beginDuration) : 1f;
        internal float TimeSinceRelease => Mathf.Max(0, sampledWorkTime - beginDuration * FishingTackle.Release);
        internal float TimeToReel => workDuration - beginDuration * FishingTackle.Release -
            (workDuration >= 1f ? finishDuration : 0f);
        internal float ReelIn => workGrip == ToolGrip.Rod && finishDuration > 0f && workDuration >= 1f
            ? Mathf.SmoothStep(0, 1, (sampledWorkTime - workDuration + finishDuration) / finishDuration) : 0f;
        private float loopCycles, loopImpact, lastLoopPosition;
        private bool timedWork;
        private int target;
        private float stride = 1f;
        internal bool HighStepping { get; private set; }
        private int WalkInput => HighStepping ? HighStepInput : (int)WorkerMotion.Walk;
        internal float WalkWeight => weights[(int)WorkerMotion.Walk] + weights[HighStepInput];
        internal double WalkRate => clips[WalkInput].GetSpeed();

        internal void UseDefaultGestures(VillageSettings settings)
        {
            actions = settings.Actions;
            if (groundSit == null)
                groundSit = settings.GroundSit;
            if (groundSitBegin == null)
                groundSitBegin = settings.GroundSitBegin;
            if (groundSitFinish == null)
                groundSitFinish = settings.GroundSitFinish;
            if (seatSit == null)
                seatSit = settings.SeatSit;
            if (seatSitBegin == null)
                seatSitBegin = settings.SeatSitBegin;
            if (seatSitFinish == null)
                seatSitFinish = settings.SeatSitFinish;
            if (jump == null)
                jump = settings.Jump;
            if (gatherSuccess == null)
                gatherSuccess = settings.GatherSuccess;
            if (gatherFailure == null)
                gatherFailure = settings.GatherFailure;
            if (turnLeft == null)
                turnLeft = settings.TurnLeft;
            if (turnRight == null)
                turnRight = settings.TurnRight;
        }

        public void Initialize(Animator animator, AnimationClip idle, AnimationClip move, AnimationClip work, AnimationClip walk = null)
        {
            fan = default;
            character = GetComponent<CharacterActor>();
            workGrip = ToolGrip.None;
            if (graph.IsValid())
                graph.Destroy();
            ClearUpperBodyLayers();
            if (animator == null || idle == null)
                return;
            move = move != null ? move : idle;
            walk = walk != null ? walk : move;
            fallbackWork = work != null ? work : idle;
            timedWork = false;
            riding = false;
            workInput = Work;
            sitInput = -1;
            target = 0;
            stride = 1f;
            HighStepping = false;
            StopStandingTurn();
            Gesture = WorkerGesture.None;
            RestPose = WorkerRestPose.None;
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            humanoid = animator.isHuman;
            rig = animator;
            deformation = CharacterDeformation.ForAnimator(animator);
            footingWorker = GetComponent<HarvestWorker>();
            mountFootPose = default;
            graph = PlayableGraph.Create("Workerborn existing character animations");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            mixer = AnimationMixerPlayable.Create(graph, clips.Length);
            animationOutput = AnimationPlayableOutput.Create(graph, "Character", animator);
            // Connect the base pose through the humanoid layers before giving it an output.
            Playable pose = humanoid ? (Playable)CreateUpperBodyLayers() : mixer;
            BindGaze();
            BindRideBones();
            ConnectPoseOutput(BindHandContact(BindBedRest(pose)));
            AnimationClip[] source =
            {
                idle,
                move,
                fallbackWork,
                walk,
                groundSit != null ? groundSit : idle,
                seatSit != null ? seatSit : idle,
                idle,
                idle,
                idle,
                idle,
                idle,
                idle,
                idle,
                idle,
                actions != null && actions.highStep != null ? actions.highStep : walk
            };
            for (int i = 0; i < source.Length; i++)
            {
                clips[i] = default;
                weights[i] = i == 0 ? 1f : 0f;
                BindClip(i, source[i]);
            }

            graph.Play();
        }

        internal float HighStepSpeed(float meanSpeed, float seconds)
        {
            if (!graph.IsValid() || actions == null || actions.highStep == null) return meanSpeed;
            // Retain the current foot when entering snow. From idle the
            // character is already supported, so the first input can push off.
            int input = target == (int)WorkerMotion.Walk ? WalkInput : target;
            double phase = target == (int)WorkerMotion.Walk || target == (int)WorkerMotion.Run
                ? clips[input].GetTime() / lengths[input] : SoftGround.PushOffPhase;
            return SoftGround.StepSpeed(meanSpeed, phase, seconds);
        }

        internal void SetWalkPace(float pace, float highStepPace = 0f)
        {
            bool deep = highStepPace > 0f && actions != null && actions.highStep != null;
            if (graph.IsValid() && deep != HighStepping)
            {
                int previous = WalkInput;
                HighStepping = deep;
                if (target == (int)WorkerMotion.Walk) SyncStride(previous, WalkInput);
            }
            if (HighStepping && graph.IsValid())
            {
                // Keep the knee lift at full weight. Only the mean pace drives
                // cadence, or the planting slowdown would be applied twice.
                stride = 1f;
                clips[HighStepInput].SetSpeed(highStepPace * lengths[HighStepInput] / SoftGround.StrideLength);
                return;
            }
            // Below normal travel speed, shorten the step by blending the
            // standing pose with the walk. Both clips retain their cadence.
            stride = Mathf.Clamp01(pace);
            if (graph.IsValid())
                clips[(int)WorkerMotion.Walk].SetSpeed(Mathf.Max(1f, pace));
        }

        private void SyncStride(int from, int to) =>
            clips[to].SetTime(clips[from].GetTime() % lengths[from] / lengths[from] * lengths[to]);

        private float StrideWeight(int input) => input == WalkInput ? stride :
            input == (int)WorkerMotion.Idle ? 1f - stride : 0f;

        // Use only when binding someone already walking at scene load.
        // Ordinary changes of pace continue to blend from the previous pose.
        internal void RestoreWalkCycle(float phase, float pace, float highStepPace = 0f)
        {
            if (!graph.IsValid())
                return;
            SetWalkPace(pace, highStepPace);
            SetAction((int)WorkerMotion.Walk);
            clips[WalkInput].SetTime(Mathf.Repeat(phase, 1f) * lengths[WalkInput]);
            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = StrideWeight(i);
                mixer.SetInputWeight(i, weights[i]);
            }
        }

        public int CurrentAction => target;
        internal bool IsSittingDown => sitInput == SitBegin && graph.IsValid();
        internal bool IsStandingUp => sitInput == SitFinish && graph.IsValid();
        internal float SeatLiftWeight
        {
            get
            {
                if (sitInput < 0 || !graph.IsValid())
                    return target == (int)WorkerMotion.SeatSit ? 1f : 0f;
                var clip = clips[sitInput];
                float phase = Mathf.Clamp01((float)clip.GetTime() / lengths[sitInput]);
                if (sitInput == SitFinish && clip.GetSpeed() >= 0d)
                    phase = 1f - phase;
                // The pose moves vertically as it seats or rises. The world-space foothold stays fixed.
                return Mathf.SmoothStep(0f, 1f, phase);
            }
        }
        internal void SkipStandUp()
        {
            if (IsStandingUp)
                FinishSitTransition();
        }
        public double ActionTime => graph.IsValid() ? clips[Input].GetTime() : 0d;
        internal WorkerGesture Gesture { get; private set; }
        internal float EatingSeconds => eatingClip != null ? Mathf.Max(.1f, eatingClip.length) : 2f;
        internal float GestureProgress => Gesture == WorkerGesture.None || !graph.IsValid()
            ? 0f : Mathf.Clamp01((float)GesturePose.GetTime() / GestureLength);
        private AnimationClipPlayable GesturePose => Gesture == WorkerGesture.Eat ? eatingPose : clips[GestureInput];
        private float GestureLength => Gesture == WorkerGesture.Eat ? EatingSeconds : lengths[GestureInput];
        private int Input => sitInput >= 0 ? sitInput : target == Work ? workInput :
            target == (int)WorkerMotion.Idle && StandingTurnAngle != 0f ? TurnInput : target;

        internal void SampleStandingTurn(float angle, float progress)
        {
            var clip = angle < 0f ? turnLeft : turnRight;
            if (angle == 0f || !humanoid || clip == null || !graph.IsValid())
            {
                StopStandingTurn();
                return;
            }
            if (clips[TurnInput].GetAnimationClip() != clip)
                BindClip(TurnInput, clip, sampled: true);
            StandingTurnAngle = angle;
            StandingTurnProgress = Mathf.Clamp01(progress);
            clips[TurnInput].SetTime(Mathf.Min(StandingTurnProgress, .999f) * lengths[TurnInput]);
        }

        internal void StopStandingTurn()
        {
            StandingTurnAngle = 0f;
            StandingTurnProgress = 0f;
        }

        private AnimationClipPlayable CreateClip(AnimationClip clip)
        {
            var input = AnimationClipPlayable.Create(graph, clip);
            input.SetApplyFootIK(false);
            return input;
        }

        private void BindLayerClip(ref AnimationClipPlayable input, int layer, AnimationClip clip)
        {
            if (input.IsValid())
            {
                if (input.GetAnimationClip() == clip) return;
                graph.Disconnect(upperBodyLayers, layer);
                graph.DestroyPlayable(input);
            }
            input = CreateClip(clip);
            graph.Connect(input, 0, upperBodyLayers, layer);
        }

        private void BindClip(int input, AnimationClip clip, bool sampled = false)
        {
            if (!clips[input].IsValid() || clips[input].GetAnimationClip() != clip)
            {
                if (clips[input].IsValid())
                {
                    graph.Disconnect(mixer, input);
                    if (input == RideInput && mountFootPose.IsValid())
                    {
                        graph.DestroyPlayable(mountFootPose);
                        mountFootPose = default;
                    }
                    graph.DestroyPlayable(clips[input]);
                }
                clips[input] = CreateClip(clip);
                graph.Connect(clips[input], 0, mixer, input);
                mixer.SetInputWeight(input, weights[input]);
            }

            lengths[input] = Mathf.Max(.01f, clip.length);
            clips[input].SetSpeed(sampled ? 0d : 1d);
        }

        public void BeginStrike(AnimationClip clip) => BeginStrike(clip, ToolGrip.None);

        internal void BeginStrike(AnimationClip clip, ToolGrip grip)
        {
            if (!graph.IsValid())
                return;
            timedWork = true;
            workGrip = grip is ToolGrip.Axe or ToolGrip.Knife ? grip : ToolGrip.None;
            if (workGrip == ToolGrip.Knife && actions != null && actions.daggerThrust != null)
                clip = actions.daggerThrust;
            loopImpact = loopCycles = 0;
            workInput = Work;
            BindClip(Work, clip != null ? clip : fallbackWork, true);
            SampleStrike(0f);
            SetAction(Work);
        }

        public void SampleStrike(float progress)
        {
            if (graph.IsValid())
                clips[Work].SetTime(Mathf.Clamp(progress, 0, .999f) * lengths[Work]);
        }

        public void BeginWork(WorkAnimationDefinition animation, float duration)
        {
            if (!graph.IsValid())
                return;

            timedWork = animation != null && animation.Loop != null;
            workGrip = timedWork ? animation.Grip : ToolGrip.None;
            workInput = Work;
            BindClip(Work, timedWork ? animation.Loop : fallbackWork, timedWork);
            clips[Work].SetTime(0d);
            SetAction(Work);
            if (!timedWork)
                return;

            workDuration = Mathf.Max(.1f, duration);
            beginDuration = animation.Begin != null ? Mathf.Min(animation.Begin.length, workDuration * .25f) : 0f;
            finishDuration = animation.Finish != null ? Mathf.Min(animation.Finish.length, workDuration * .25f) : 0f;
            if (beginDuration > 0)
                BindClip(WorkBegin, animation.Begin, true);
            if (finishDuration > 0)
                BindClip(WorkFinish, animation.Finish, true);
            loopCycles = Mathf.Max(1, Mathf.Round((workDuration - beginDuration - finishDuration) / lengths[Work]));
            loopImpact = animation.LoopImpact;
            lastLoopPosition = 0f;
            SampleWork(0f);
        }

        public bool SampleWork(float progress)
        {
            if (!timedWork || !graph.IsValid())
                return false;

            float elapsed = Mathf.Clamp01(progress) * workDuration;
            sampledWorkTime = elapsed;
            float finishAt = workDuration - finishDuration;
            float loopPosition = WorkLoopPosition(progress);
            bool impact = loopImpact > 0f && Mathf.FloorToInt(loopPosition - loopImpact) > Mathf.FloorToInt(lastLoopPosition - loopImpact);
            lastLoopPosition = loopPosition;
            float phase;
            if (elapsed < beginDuration)
            {
                workInput = WorkBegin;
                phase = elapsed / beginDuration;
            }
            else if (finishDuration > 0 && elapsed >= finishAt)
            {
                workInput = WorkFinish;
                phase = (elapsed - finishAt) / finishDuration;
            }
            else
            {
                workInput = Work;
                phase = Mathf.Repeat(loopPosition, 1f);
            }

            clips[workInput].SetTime(phase * lengths[workInput]);
            return impact;
        }

        private float WorkLoopPosition(float progress) =>
            loopCycles * Mathf.Clamp01((Mathf.Clamp01(progress) * workDuration - beginDuration) /
                (workDuration - finishDuration - beginDuration));

        internal (float Confirmed, float Next) WorkSteps(float progress)
        {
            if (!timedWork || loopImpact <= 0f || loopCycles < 1f)
                return (Mathf.Clamp01(progress), 0f);
            float hits = Mathf.Clamp(Mathf.Floor(WorkLoopPosition(progress) - loopImpact) + 1f, 0f, loopCycles);
            return (hits / loopCycles, Mathf.Min(hits + 1f, loopCycles) / loopCycles);
        }

        internal void SetStationWork(AnimationClip clip)
        {
            if (!graph.IsValid()) return;
            if (clip == null) return;
            if (!timedWork && clips[Work].GetAnimationClip() == clip) return;
            timedWork = false;
            workGrip = ToolGrip.None;
            workInput = Work;
            BindClip(Work, clip);
            clips[Work].SetTime(0d);
        }

        public void SetAction(int action)
        {
            int next = Mathf.Clamp(action, 0, (int)WorkerMotion.SeatSit);
            if (next != (int)WorkerMotion.Idle && Gesture is WorkerGesture.GatherSuccess or WorkerGesture.GatherFailure)
                SetGesture(WorkerGesture.None);
            if (next == target)
                return;
            if (graph.IsValid())
            {
                bool stillSittingDown = sitInput == SitBegin && clips[SitBegin].GetTime() < lengths[SitBegin];
                sitInput = -1;
                if (next == (int)WorkerMotion.GroundSit || next == (int)WorkerMotion.SeatSit)
                    PlaySitTransition(SitBegin, next == (int)WorkerMotion.SeatSit ? seatSitBegin : groundSitBegin);
                else if (next == (int)WorkerMotion.Idle && target >= (int)WorkerMotion.GroundSit)
                    PlayStandUp(stillSittingDown);
                if ((next == Work && !timedWork) || next >= (int)WorkerMotion.GroundSit)
                    clips[next].SetTime(0d);
                else if ((next == 1 || next == 3) && (target == 1 || target == 3))
                    SyncStride(target == (int)WorkerMotion.Walk ? WalkInput : target,
                        next == (int)WorkerMotion.Walk ? WalkInput : next);
                else if (next == (int)WorkerMotion.Walk && HighStepping)
                    clips[HighStepInput].SetTime(SoftGround.PushOffPhase * lengths[HighStepInput]);
            }
            if (next != (int)WorkerMotion.Walk) HighStepping = false;
            target = next;
        }

        internal void SetGesture(WorkerGesture gesture, float progress = 0f)
        {
            if (!graph.IsValid())
                return;
            if (gesture == WorkerGesture.Eat && humanoid && eatingClip != null)
            {
                if (!eatingPose.IsValid())
                {
                    BindLayerClip(ref eatingPose, MealLayer, eatingClip);
                    eatingMask = UpperBodyMask(AvatarMaskBodyPart.Head);
                    upperBodyLayers.SetLayerMaskFromAvatarMask(MealLayer, eatingMask);
                }
                Gesture = WorkerGesture.Eat;
                eatingPose.SetTime(Mathf.Clamp(progress, 0f, .999f) * EatingSeconds);
                eatingPose.SetSpeed(1d);
                return;
            }
            if (Gesture == WorkerGesture.Eat)
            {
                eatingPose.SetSpeed(0d);
                ClearFoodInHand();
            }
            AnimationClip clip = gesture switch
            {
                WorkerGesture.Jump => jump,
                WorkerGesture.GatherSuccess => gatherSuccess,
                WorkerGesture.GatherFailure => gatherFailure,
                WorkerGesture.TimberToss => timberToss,
                _ => null
            };
            if (clip == null)
            {
                Gesture = WorkerGesture.None;
                clips[GestureInput].SetSpeed(0d);
                return;
            }

            Gesture = gesture;
            BindClip(GestureInput, clip);
            float duration = gesture == WorkerGesture.Jump ? JumpSeconds : Mathf.Min(1.15f, lengths[GestureInput]);
            clips[GestureInput].SetTime(Mathf.Clamp(progress, 0f, .999f) * lengths[GestureInput]);
            clips[GestureInput].SetSpeed(lengths[GestureInput] / duration);
        }

        internal void ConfigureTimberToss(AnimationClip clip) => timberToss = clip;
        internal void ConfigureEating(AnimationClip clip) => eatingClip = clip;

        internal void SetRestPose(WorkerRestPose pose, AnimationClip clip, float progress = 0f)
        {
            if (pose == WorkerRestPose.None)
            {
                RestPose = pose;
                restBed = null;
                return;
            }
            if (RestPose != pose && graph.IsValid())
            {
                SkipStandUp();
                ClearGaze();
                SetGesture(WorkerGesture.None);
                StopEmote();
                if (clip != null)
                    BindClip(RestInput, clip, sampled: true);
            }
            RestPose = pose;
            restDuration = clip != null ? Mathf.Max(.1f, clip.length) : .6f;
            restStartedAt = Time.unscaledTime - restDuration * Mathf.Clamp01(progress);
            SampleRestPose();
        }

        private void SampleRestPose()
        {
            if (graph.IsValid() && RestPose != WorkerRestPose.None)
                clips[RestInput].SetTime(Mathf.Min(RestProgress, .997f) * lengths[RestInput]);
        }

        private void StartConversationClip(AnimationClip clip, bool headOnly, float seconds, float elapsed)
        {
            BindLayerClip(ref conversationPose, ConversationLayer, clip);
            var mask = headOnly
                ? listeningMask ??= UpperBodyMask(AvatarMaskBodyPart.Head, includeArms: false)
                : conversationMask ??= UpperBodyMask(AvatarMaskBodyPart.Head);
            upperBodyLayers.SetLayerMaskFromAvatarMask(ConversationLayer, mask);
            float speed = clip.length / seconds;
            conversationPose.SetTime(elapsed * speed);
            conversationPose.SetSpeed(speed);
            showingConversationGesture = true;
        }

        internal void SampleMeal(float phase)
        {
            if (Gesture != WorkerGesture.Eat)
                return;
            eatingPose.SetTime(Mathf.Clamp(phase, 0f, .999f) * EatingSeconds);
            eatingPose.SetSpeed(0d);
        }

        internal void ShowMeal(ItemDefinition food, Transform model, CharacterDefinition appearance)
        {
            if (Gesture != WorkerGesture.Eat || food == shownFood)
                return;
            ClearFoodInHand();
            shownFood = food;
            if (food == null || food.EatingPart == null)
                return;
            foodInHand = CharacterAssembler.AttachPart(food.EatingPart, model, appearance: appearance, optional: true);
            if (foodInHand != null)
                foreach (var child in foodInHand.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = rig.gameObject.layer;
        }

        private void ClearFoodInHand()
        {
            shownFood = null;
            if (foodInHand == null)
                return;
            foodInHand.SetActive(false);
            Destroy(foodInHand);
            foodInHand = null;
        }

        private AnimationClip SetRidePose(bool active, AnimationClip pose)
        {
            riding = active;
            if (!riding || !graph.IsValid()) return null;
            SkipStandUp();
            StopEmote();
            SetGesture(WorkerGesture.None);
            if (pose == null) pose = clips[0].GetAnimationClip();
            BindClip(RideInput, pose, sampled: true);
            clips[RideInput].SetTime(0d);
            if (mountFootPose.IsValid())
            {
                var feet = mountFootPose.GetJobData<MountFootPose>();
                feet.Enabled = 0;
                mountFootPose.SetJobData(feet);
            }
            return pose;
        }

        internal void SetRiding(VillageMount mount, Transform riderVisual = null)
        {
            var pose = SetRidePose(mount != null, mount != null ? mount.RiderPose : null);
            if (pose == null) return;
            if (!humanoid || !pose.isHumanMotion || riderVisual == null)
                return;

            // Footrests are relative to the rider anchor so they follow the animated mount.
            var job = mountFootPose.IsValid() ? mountFootPose.GetJobData<MountFootPose>() :
                new MountFootPose { Root = rig.BindSceneTransform(riderVisual) };
            bool hasFootrests = mount.TryGetFootrests(out job.Left, out job.Right);
            job.Enabled = hasFootrests ? 1 : 0;
            if (mountFootPose.IsValid())
                mountFootPose.SetJobData(job);
            else if (hasFootrests)
            {
                graph.Disconnect(mixer, RideInput);
                mountFootPose = AnimationScriptPlayable.Create(graph, job, 1);
                graph.Connect(clips[RideInput], 0, mountFootPose, 0);
                graph.Connect(mountFootPose, 0, mixer, RideInput);
                mixer.SetInputWeight(RideInput, weights[RideInput]);
            }
        }

        private struct MountFootPose : IAnimationJob
        {
            public TransformSceneHandle Root;
            public Vector3 Left, Right;
            public int Enabled;

            public void ProcessRootMotion(AnimationStream stream) { }

            public void ProcessAnimation(AnimationStream stream)
            {
                if (Enabled == 0 || !stream.isHumanStream || !Root.IsValid(stream))
                    return;
                var body = stream.AsHuman();
                Vector3 position = Root.GetPosition(stream);
                Quaternion rotation = Root.GetRotation(stream);
                PositionFoot(body, AvatarIKGoal.LeftFoot, AvatarIKHint.LeftKnee, Left, position, rotation);
                PositionFoot(body, AvatarIKGoal.RightFoot, AvatarIKHint.RightKnee, Right, position, rotation);
                body.SolveIK();
            }

            private static void PositionFoot(AnimationHumanStream body, AvatarIKGoal goal, AvatarIKHint knee,
                Vector3 offset, Vector3 position, Quaternion rotation)
            {
                body.SetGoalPosition(goal, position + rotation * offset);
                body.SetGoalWeightPosition(goal, 1f);
                var bend = new Vector3(offset.x * 1.2f, offset.y + .34f, offset.z + .28f);
                body.SetHintPosition(knee, position + rotation * bend);
                body.SetHintWeightPosition(knee, .85f);
            }
        }

        internal void PlayTimberToss(AnimationClip clip)
        {
            ConfigureTimberToss(clip);
            SetGesture(WorkerGesture.TimberToss);
        }

        internal void SetOvereating(float amount) => deformation?.SetFullness(amount);

        // Keep navigation, targets and the camera on the terrain. Only the
        // evaluated body bears weight in loose snow, once per pair.
        private float SnowLoad
        {
            get
            {
                if (back != null)
                {
                    float seat = new MotionKeys.Passenger(back.footingWorker?.CarryPhase ?? 0f, limpPassenger).Seat;
                    return Mathf.Lerp(limpPassenger ? 0f : 1f, back.SnowLoad, seat);
                }
                if (riding || footingWorker == null || !footingWorker.HasGroundedTravel || CurrentBed != null) return 0f;
                // Meet a prone passenger on the snow, then take the weight
                // on the legs as they straighten. The boots stay on soil.
                if (footingWorker.Passenger != null && footingWorker.Passenger.CarriedUnconscious)
                    return MotionKeys.RescueSnowLoad(footingWorker.CarryPhase);
                // Contact with the snow is determined by the sampled pose.
                // The tail of a fall clip can hold a flat pose for seconds.
                if (RestPose != WorkerRestPose.None) return 1f;
                if (IsStandingUp || IsSittingDown) return 1f - SeatLiftWeight;
                return target >= (int)WorkerMotion.GroundSit ? 0f : 1f;
            }
        }

        private void LateUpdate()
        {
            UpdateVesselProp();
            UpdateStationTool();
            ReachWorkpiece();
            // Visibility only. A held tool follows its authored socket on the animated hand.
            var tool = ReplicaEquipment?.HandTool ?? character?.HandTool;
            if (tool != null)
            {
                bool show = !carrying && !riding && vesselProp == null && workshopClip == null &&
                    RestPose == WorkerRestPose.None && target < (int)WorkerMotion.GroundSit &&
                    sitInput < 0 && !showingConversationGesture &&
                    Gesture is not (WorkerGesture.Eat or WorkerGesture.TimberToss or WorkerGesture.GatherSuccess or WorkerGesture.GatherFailure) &&
                    (footingWorker == null || footingWorker.Passenger == null) &&
                    (target != Work || tool.Definition.Grip == workGrip);
                if (ReplicaEquipment != null) ReplicaEquipment.ShowHandTool(show);
                else character.ShowHandTool(show);
                if (tool.Definition.Grip == ToolGrip.Rod)
                    tool.Flex(show && target == Work ? FishingTackle.Flex(CastPhase, ReelIn) : 0f);
            }
            int travel = target == (int)WorkerMotion.Walk ? WalkInput : target;
            float trailSeconds = (target == (int)WorkerMotion.Walk || target == (int)WorkerMotion.Run) && graph.IsValid()
                ? FootContact.TrailSeconds(lengths[travel], (float)clips[travel].GetSpeed()) : 0f;
            deformation?.SetMotionContext(!riding && !IsStandingUp &&
                target < (int)WorkerMotion.GroundSit && RestPose == WorkerRestPose.None && Gesture != WorkerGesture.Jump,
                (WorkerMotion)target, footingWorker, RestPose, trailSeconds, SnowLoad);
        }

        internal void SetCarrying(AnimationClip clip, bool active)
        {
            carrying = active;
            if (!active || !graph.IsValid() || !humanoid || clip == null || carryPose.IsValid())
                return;
            carryMask = UpperBodyMask(AvatarMaskBodyPart.Body);
            carryPose = CreateClip(clip);
            var hands = AnimationScriptPlayable.Create(graph, new OverheadCarry { Root = rig.BindSceneTransform(transform) }, 1);
            graph.Connect(carryPose, 0, hands, 0);
            graph.Connect(hands, 0, upperBodyLayers, CarryLayer);
            upperBodyLayers.SetLayerMaskFromAvatarMask(CarryLayer, carryMask);
        }

        private AnimationLayerMixerPlayable CreateUpperBodyLayers()
        {
            upperBodyLayers = AnimationLayerMixerPlayable.Create(graph, SupportLayer + 1);
            graph.Connect(mixer, 0, upperBodyLayers, 0);
            upperBodyLayers.SetInputWeight(0, 1f);
            upperBodyLayers.SetInputWeight(CarryLayer, 0f);
            upperBodyLayers.SetInputWeight(MealLayer, 0f);
            upperBodyLayers.SetInputWeight(ConversationLayer, 0f);
            upperBodyLayers.SetInputWeight(InteractionLayer, 0f);
            upperBodyLayers.SetInputWeight(SupportLayer, 0f);
            return upperBodyLayers;
        }

        private static AvatarMask UpperBodyMask(AvatarMaskBodyPart extra, bool includeArms = true)
        {
            var mask = new AvatarMask();
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            {
                var part = (AvatarMaskBodyPart)i;
                mask.SetHumanoidBodyPartActive(part, part == extra || includeArms &&
                    part is (AvatarMaskBodyPart.LeftArm or AvatarMaskBodyPart.RightArm or
                    AvatarMaskBodyPart.LeftFingers or AvatarMaskBodyPart.RightFingers));
            }
            return mask;
        }

        private struct OverheadCarry : IAnimationJob
        {
            public TransformSceneHandle Root;

            public void ProcessRootMotion(AnimationStream stream) { }

            public void ProcessAnimation(AnimationStream stream)
            {
                if (!stream.isHumanStream || !Root.IsValid(stream))
                    return;
                var human = stream.AsHuman();
                Vector3 position = Root.GetPosition(stream);
                Quaternion rotation = Root.GetRotation(stream);
                Vector3 underLog = TimberLocation.CarryOffset(0) + Vector3.down * .22f;
                PositionHand(AvatarIKGoal.LeftHand, AvatarIKHint.LeftElbow, -.34f);
                PositionHand(AvatarIKGoal.RightHand, AvatarIKHint.RightElbow, .34f);
                human.SolveIK();

                void PositionHand(AvatarIKGoal goal, AvatarIKHint elbow, float side)
                {
                    human.SetGoalPosition(goal, position + rotation * (underLog + Vector3.right * side));
                    human.SetGoalWeightPosition(goal, 1f);
                    human.SetHintPosition(elbow, position + rotation * new Vector3(side * 1.6f, underLog.y - .27f, .03f));
                    human.SetHintWeightPosition(elbow, .75f);
                }
            }
        }

        private void PlaySitTransition(int input, AnimationClip clip)
        {
            if (clip == null)
                return;
            BindClip(input, clip);
            clips[input].SetTime(0);
            clips[input].SetSpeed(SitSpeed);
            sitInput = input;
        }

        private void PlayStandUp(bool stillSittingDown)
        {
            if (!stillSittingDown)
            {
                PlaySitTransition(SitFinish, target == (int)WorkerMotion.SeatSit ? seatSitFinish : groundSitFinish);
                return;
            }

            double time = clips[SitBegin].GetTime();
            if (time <= 0d)
                return;
            PlaySitTransition(SitFinish, clips[SitBegin].GetAnimationClip());
            clips[SitFinish].SetTime(time);
            clips[SitFinish].SetSpeed(-SitSpeed);
        }

        private void FinishSitTransition()
        {
            var clip = clips[sitInput];
            clip.SetTime(clip.GetSpeed() < 0d ? 0d : lengths[sitInput]);
            clip.SetSpeed(0d);
            if (sitInput == SitBegin)
                clips[target].SetTime(0d);
            sitInput = -1;
        }

        private void Update()
        {
            if (!graph.IsValid())
                return;
            if (sitInput >= 0)
            {
                var clip = clips[sitInput];
                if (clip.GetSpeed() < 0d ? clip.GetTime() <= 0d : clip.GetTime() >= lengths[sitInput])
                    FinishSitTransition();
            }
            if (Gesture != WorkerGesture.None && GesturePose.GetTime() >= GestureLength)
            {
                GesturePose.SetTime(GestureLength * .999f);
                SetGesture(WorkerGesture.None);
            }
            SampleRestPose();
            if (RestPose == WorkerRestPose.Wake && RestProgress >= 1f)
                SetRestPose(WorkerRestPose.None, null);
            UpdateBedRest();
            float total = 0f;
            int activeInput = RestPose != WorkerRestPose.None ? RestInput :
                riding ? RideInput : Gesture is WorkerGesture.None or WorkerGesture.Eat ? Input : GestureInput;
            float turnWeight = activeInput == TurnInput ? Mathf.Clamp01(Mathf.Abs(StandingTurnAngle) / 65f) : 0f;
            for (int i = 0; i < clips.Length; i++)
            {
                if ((i != Work || !timedWork) && (i < WorkBegin || i == HighStepInput) && clips[i].GetTime() >= lengths[i])
                    clips[i].SetTime(clips[i].GetTime() % lengths[i]);
                float weight = activeInput == TurnInput ? (i == TurnInput ? turnWeight : i == 0 ? 1f - turnWeight : 0f)
                    : activeInput == (int)WorkerMotion.Walk ? StrideWeight(i)
                    : i == activeInput ? 1f : 0f;
                weights[i] = Mathf.MoveTowards(weights[i], weight, Time.deltaTime * 8f);
                total += weights[i];
            }

            for (int i = 0; i < clips.Length; i++)
                mixer.SetInputWeight(i, weights[i] / Mathf.Max(0.001f, total));
            if (carryPose.IsValid())
            {
                BlendUpperBody(CarryLayer, carrying && Gesture == WorkerGesture.None);
                double duration = carryPose.GetAnimationClip().length;
                if (duration > 0d && carryPose.GetTime() >= duration)
                    carryPose.SetTime(carryPose.GetTime() % duration);
            }
            if (eatingPose.IsValid())
            {
                bool eating = Gesture == WorkerGesture.Eat;
                BlendUpperBody(MealLayer, eating);
                if (foodInHand != null)
                    foodInHand.SetActive(eating && GestureProgress < .76f);
            }
            UpdateInteraction();
            UpdateEmote();
            UpdateGaze();
        }

        private void BlendUpperBody(int layer, bool active) =>
            upperBodyLayers.SetInputWeight(layer, Mathf.MoveTowards(upperBodyLayers.GetInputWeight(layer),
                active ? 1f : 0f, Time.deltaTime * 9f));

        private void ClearUpperBodyLayers()
        {
            ClearFoodInHand();
            ClearStationTool();
            ClearInteraction();
            if (carryMask != null)
                Destroy(carryMask);
            if (eatingMask != null)
                Destroy(eatingMask);
            if (conversationMask != null)
                Destroy(conversationMask);
            if (listeningMask != null)
                Destroy(listeningMask);
            carryMask = eatingMask = conversationMask = listeningMask = null;
            carryPose = eatingPose = conversationPose = default;
            upperBodyLayers = default;
            carrying = false;
            showingConversationGesture = false;
            emote = default;
        }

        private void OnDisable()
        {
            fan = default;
            StopSeatedReach();
            workshopClip = null;
            ClearStationTool();
            ClearVessel();
        }

        private void OnDestroy()
        {
            ClearVessel();
            if (graph.IsValid())
                graph.Destroy();
            ClearUpperBodyLayers();
        }
    }
}
