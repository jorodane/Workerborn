using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private bool ambushRunning;
        private void CheckShoreAmbush()
        {
            if (!State.ExtendedCamp || !State.CanMakeWish || ambushRunning || InRebirthZone || AwaitingWorldCommand ||
                IsWorldTransitioning || WorldToolInput || CharacterCreationFlow.IsOpen || cameraRig == null ||
                StoryRelic == null || !worker.InReach(StoryRelic.transform.position, 4.4f)) return;
            StartCoroutine(ShoreAmbush(StoryRelic.transform.position));
        }

        private static void BearMotion(Transform animal, string state)
        {
            var animator = animal.GetComponentInChildren<Animator>();
            if (animator == null || animator.runtimeAnimatorController == null) return;
            int hash = Animator.StringToHash("Base Layer." + state);
            animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            if (animator.HasState(0, hash)) animator.CrossFadeInFixedTime(hash, .085f);
        }

        private static Transform Apparition(GameObject model, Transform parent, Vector3 position, Quaternion facing)
        {
            // This is only a visual double. Never start another NPC schedule, spawn
            // an interactable, or register another character with the world.
            var host = Node(parent, "환영", position);
            host.gameObject.SetActive(false);
            host.rotation = facing;
            var copy = Instantiate(model, host, false);
            copy.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            foreach (var behaviour in copy.GetComponentsInChildren<Behaviour>(true))
                if (behaviour is Animator animation) animation.applyRootMotion = false;
                else behaviour.enabled = false;
            foreach (var body in copy.GetComponentsInChildren<Rigidbody>(true)) body.isKinematic = true;
            foreach (var shape in copy.GetComponentsInChildren<Collider>(true)) shape.enabled = false;
            copy.SetActive(true);
            host.gameObject.SetActive(true);
            return host;
        }

        private IEnumerator ShoreAmbush(Vector3 shrine)
        {
            ambushRunning = true;
            using var pause = ClockPauses.Pause();
            worker.Cancel();
            hud.CloseDialogue();
            hud.CloseWorldContext();
            var root = Node(transform, "물가의 습격", Vector3.zero);
            var shot = Node(root, "유물 시점", cameraRig.transform.position);
            shot.rotation = cameraRig.transform.rotation;
            cameraRig.StoryShot = shot;
            var hidden = new List<Renderer>();
            Vector3 feet = worker.StandingPosition;
            Vector3 start = SurfacePosition(244, -260);
            var hit = Vector3.MoveTowards(feet, start, 1.12f);
            var color = new Color(.37f, .87f, 1f);
            var bear = settings.bearModel != null ? Apparition(settings.bearModel, root, start, Quaternion.LookRotation(hit - start)) : null;
            var glow = Node(root, "유물의 빛", shrine + Vector3.up * 1.35f).gameObject.AddComponent<Light>();
            glow.color = color;
            glow.range = 7f;
            glow.intensity = 0;
            Vector3 focus = feet + Vector3.up * .84f;
            Vector3 view = feet + new Vector3(-3, 3.15f, 6);
            void Aim(Vector3 position, Vector3 subject)
            {
                var blend = TitleSettingsView.ReducedMotion ? 1 : 1 - Mathf.Exp(-5 * Time.unscaledDeltaTime);
                shot.position = Vector3.Lerp(shot.position, position, blend);
                shot.rotation = Quaternion.Slerp(shot.rotation, Quaternion.LookRotation(subject - position), blend);
            }
            IEnumerator Rush(bool flee)
            {
                if (bear == null) yield break;
                var direction = Vector3.ProjectOnPlane(flee ? start - hit : hit - start, Vector3.up);
                var turnFrom = bear.rotation;
                var facing = direction.sqrMagnitude < .0001f ? turnFrom : Quaternion.LookRotation(direction);
                BearMotion(bear, "Run");
                for (float t = 0; t < 1; t += Time.unscaledDeltaTime / (flee ? 1.65f : 2.45f))
                {
                    float progress = MotionKeys.Rush(flee ? Mathf.InverseLerp(.12f, 1, t) : t);
                    var p = Vector3.Lerp(start, hit, flee ? 1 - progress : progress);
                    bear.position = SurfacePosition(p.x, p.z);
                    bear.rotation = Quaternion.Slerp(turnFrom, facing, MotionKeys.Ramp(0, .16f, t));
                    if (!flee) Aim(view, Vector3.Lerp(focus, bear.position + Vector3.up, .26f));
                    yield return null;
                }
            }
            try
            {
                hud.ShowToast("얼음 아래로 물이 흐른다. 뒤에서 들리는 소리는…?");
                yield return Rush(false);
                var attacker = bear != null ? bear.GetComponentInChildren<Animator>() : null;
                int strike = Animator.StringToHash("Base Layer.Attack");
                bool canStrike = attacker != null && attacker.runtimeAnimatorController != null && attacker.HasState(0, strike);
                for (float t = 0; t < .32f; t += Time.unscaledDeltaTime)
                {
                    if (canStrike) attacker.Play(strike, 0, MotionKeys.Windup(t / .32f));
                    yield return null;
                }
                if (canStrike) attacker.Play(strike, 0, MotionKeys.AnimalImpact);
                worker.BeginCollapse();
                yield return new WaitForSecondsRealtime(.29f);
                if (bear != null) BearMotion(bear, "Idle_A");
                yield return new WaitForSecondsRealtime(.55f);
                var source = glow.transform.position;
                for (float t = 0; t < 1; t += Time.unscaledDeltaTime / 1.4f)
                {
                    Aim(shrine + new Vector3(-3.4f, 2.7f, 3.6f), source);
                    glow.intensity = 14 * t;
                    yield return null;
                }
                var guide = Vector3.MoveTowards(shrine, feet, 1.65f);
                guide = SurfacePosition(guide.x, guide.z);
                effects?.PlayLevelUp(guide + Vector3.up);
                if (rebirthZone != null && rebirthZone.Guide != null)
                    Apparition(rebirthZone.Guide.gameObject, root, guide,
                        Quaternion.LookRotation((feet - guide).sqrMagnitude < .01f ? Vector3.left : feet - guide));
                yield return Rush(true);
                if (bear != null) bear.gameObject.SetActive(false);
                hud.ShowToast("운명의 인도자  ·  많이 아팠지, 아가. 이제 내 품에서 쉬렴.");
                var center = (guide + feet) * .5f;
                var ray = Piece(root, Vector3.zero, Vector3.one * .19f, color, 0, PrimitiveType.Sphere);
                var light = ray.gameObject.AddComponent<Light>();
                light.color = color;
                light.range = 3.5f;
                for (float t = 0; t < 1; t += Time.unscaledDeltaTime / 3f)
                {
                    float progress = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.45f, .92f, t));
                    ray.position = Vector3.Lerp(guide + Vector3.up * 1.32f, feet + Vector3.up * .32f, progress);
                    light.intensity = 2 + 12 * progress;
                    Aim(center + new Vector3(-2.4f, 2.65f, 4.5f), center + Vector3.up * .65f);
                    yield return null;
                }
                foreach (var renderer in worker.GetComponentsInChildren<Renderer>())
                    if (renderer.enabled) { renderer.enabled = false; hidden.Add(renderer); }
                ray.localScale = Vector3.one * .01f;
                if (State.CanMakeWish && PerformWorld(CampaignAction.MakeWish, State.Rules.Story.relicId))
                {
                    float timeout = Time.unscaledTime + 8;
                    while (!InRebirthZone && (IsWorldTransitioning || AwaitingWorldCommand) && Time.unscaledTime < timeout)
                        yield return null;
                }
            }
            finally
            {
                cameraRig.StoryShot = null;
                foreach (var renderer in hidden) if (renderer != null) renderer.enabled = true;
                if (worker != null) worker.StandUpFromBed();
                Destroy(root.gameObject);
                ambushRunning = false;
            }
        }
    }
}
