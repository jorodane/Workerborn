using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    // The resident is the conversation target. The stall only points to whoever is minding it.
    internal sealed class MarketKeeper : VillageInteractable
    {
        internal int Shop = -1;
        internal int Neighbour { get; private set; } = -1;
        internal bool Present;

        private WorkerAnimation driver;
        private WorkerMotion activity;
        private bool inConversation;
        private int gestureId;

        internal void Bind(int who, WorkerAnimation animation, bool seller)
        {
            Neighbour = who;
            driver = animation;
            Initialize(seller ? VillageRole.Merchant : VillageRole.Resident, NeighbourNote.Name(who), ResidentStory.For(who).Trade);
        }

        internal WorkerMotion PrepareWork(AnimationClip clip)
        {
            if (clip == null) return WorkerMotion.Idle;
            driver.SetStationWork(clip);
            return WorkerMotion.Work;
        }

        // A local conversation pauses only the working pose. Scheduled travel,
        // meal breaks and simulated sales keep their world time.
        internal void SetActivity(WorkerMotion current, float pace = 0f)
        {
            activity = current;
            if (current is WorkerMotion.Walk or WorkerMotion.Run) driver.SetWalkPace(pace);
            driver.SetAction((int)(current == WorkerMotion.Work && inConversation ? WorkerMotion.Idle : current));
        }

        internal void ListenTo(Vector3 eyes)
        {
            if (!inConversation)
            {
                inConversation = true;
                SetActivity(activity);
            }
            driver.SetGazeTarget(eyes);
        }

        internal void Respond(VillageSettings settings, ConversationGesture gesture)
        {
            if (!inConversation || !driver.CanPlayEmote || activity is WorkerMotion.Run or WorkerMotion.Walk) return;
            var clip = settings.ConversationClip(gesture);
            if (clip != null) gestureId = driver.PlayEmote(gesture, clip, 1.8f, default);
        }

        internal void ResumeActivity()
        {
            if (!inConversation) return;
            inConversation = false;
            if (gestureId != 0) driver.StopEmote(gestureId);
            gestureId = 0;
            driver.SetGazeTarget(null);
            SetActivity(activity);
        }

        protected override void Interact(HarvestWorker worker)
        {
            var game = worker.Village;
            if (!worker.IsLocallyControlled || game == null) { base.Interact(worker); return; }
            if (Present && game.AtCounter(Shop) == this) game.ApproachCounter(Shop);
            else worker.CommandApproach(this, () => game.Hud.OpenDialogue(this));
        }

        public override void AddContextActions(VillagePrototype game, List<WorldContextAction> actions)
        {
            actions.Add(new WorldContextAction("대화하기", () => RequestInteraction(game.Worker)));
            if (Present && game.AtCounter(Shop) == this) game.AddStallActions(Shop, actions);
        }
    }
}
