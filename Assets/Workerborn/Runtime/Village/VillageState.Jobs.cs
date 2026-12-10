using System;
using System.Collections.Generic;
using System.Linq;

namespace Workerborn
{
    [Serializable]
    public sealed class PartTimeJobSave
    {
        public string id;
        public int day = -1;
        public JobStatus status;
        public int completions;
        public int quantity, gold, experience;
        public string rewardItemId;
        public int rewardItemCount;

        internal PartTimeJobSave Copy() => (PartTimeJobSave)MemberwiseClone();
    }

    public sealed partial class VillageState
    {
        private readonly Dictionary<string, PartTimeJobSave> jobRecords = new Dictionary<string, PartTimeJobSave>(StringComparer.Ordinal);
        private string selectedJobId;

        internal PartTimeJobRule CurrentJobRule => Rules.FindJob(selectedJobId);
        private PartTimeJobSave CurrentJob => JobRecord(selectedJobId);
        internal PartTimeJobSave JobRecord(string id) =>
            id != null && jobRecords.TryGetValue(id, out var record) ? record : null;

        internal bool ActiveJobWindow => CurrentJobRule is PartTimeJobRule job && job.IsOpen(this) && LastJobDay == job.ScheduleDay(this);
        public int LastJobDay => CurrentJob?.day ?? -1;
        public JobStatus Job => CurrentJob?.status ?? JobStatus.None;
        public int JobRequirement => CurrentJob?.quantity ?? 0;
        public int JobReward => CurrentJob?.gold ?? 0;
        public int JobExperience => CurrentJob?.experience ?? 0;
        public string JobRewardItemId => CurrentJob?.rewardItemId;
        public int JobRewardItemCount => CurrentJob?.rewardItemCount ?? 0;

        private int TierIndex(PartTimeJobRule job)
        {
            int tier = 0;
            int completions = JobRecord(job.Id)?.completions ?? 0;
            for (int i = 0; i < job.Tiers.Length; i++)
                if (completions >= job.Tiers[i].RequiredCompletions)
                    tier = i;
            return tier;
        }

        public int CareerTier => CurrentJobRule != null ? TierIndex(CurrentJobRule) + 1 : 0;
        internal JobTier OfferedTier(PartTimeJobRule job) => job.Tiers[TierIndex(job)];
        internal int OfferedQuantity(PartTimeJobRule job) => OfferedTier(job).Quantity + (FarmLevel - 1) * job.ExtraQuantity;
        internal int OfferedGold(PartTimeJobRule job) => OfferedTier(job).Gold + (FarmLevel - 1) * job.ExtraGold;
        internal int OfferedExperience(PartTimeJobRule job) => OfferedTier(job).Experience + (FarmLevel - 1) * job.ExtraExperience;
        public JobTier OfferedJobTier => CurrentJobRule != null ? OfferedTier(CurrentJobRule) : null;
        public int OfferedJobRequirement => CurrentJobRule != null ? OfferedQuantity(CurrentJobRule) : 0;
        public int OfferedJobReward => CurrentJobRule != null ? OfferedGold(CurrentJobRule) : 0;
        public int OfferedJobExperience => CurrentJobRule != null ? OfferedExperience(CurrentJobRule) : 0;
        public bool JobWindowOpen => CurrentJobRule?.IsOpen(this) == true;

        internal bool HasOtherActiveJob(string id) => Job == JobStatus.Active && selectedJobId != id;

        internal bool CanAcceptJobOffer(PartTimeJobRule job) => job != null && !AwaitingIncarnation && job.IsOpen(this) &&
            !HasOtherActiveJob(job.Id) && JobRecord(job.Id)?.day != job.ScheduleDay(this);

        internal bool CanCompleteJobOffer(PartTimeJobRule job) => job != null && !AwaitingIncarnation && job.IsOpen(this) &&
            Job == JobStatus.Active && selectedJobId == job.Id && LastJobDay == job.ScheduleDay(this) && Inventory.AvailableCount(job.ItemId) >= JobRequirement;

        public bool TryAcceptJob() => TryAcceptJob(Rules.DefaultJob?.Id);

        internal bool TryAcceptJob(string id)
        {
            var job = string.IsNullOrWhiteSpace(id) ? null : Rules.FindJob(id);
            if (job == null || AwaitingIncarnation)
                return Result(false, "등록된 아르바이트가 없어요.");
            if (!job.IsAvailable(this))
                return Result(false, "일터가 준비되면 아르바이트를 받을 수 있어요.");
            if (!job.IsOpen(this))
                return Result(false, $"접수·납품 시간은 {job.Start / 60:00}:{job.Start % 60:00}~{job.End / 60:00}:{job.End % 60:00}입니다.");
            if (HasOtherActiveJob(job.Id))
                return Result(false, "진행 중인 아르바이트를 먼저 마쳐 주세요.");
            var record = JobRecord(job.Id);
            if (record?.day == job.ScheduleDay(this))
                return Result(false, "오늘의 아르바이트는 이미 받았어요. 내일 다시 찾아와 주세요.");
            string document = job.DocumentItemId;
            if (!string.IsNullOrEmpty(document) && Inventory.Count(document) == 0 && !Inventory.TryAdd(document, 1))
                return Result(false, "계약서를 넣을 소지품 공간이 부족합니다.");
            AcceptIntroQuest();
            var tier = OfferedTier(job);
            record = new PartTimeJobSave
            {
                id = job.Id,
                day = job.ScheduleDay(this),
                status = JobStatus.Active,
                completions = record?.completions ?? 0,
                quantity = OfferedQuantity(job),
                gold = OfferedGold(job),
                experience = OfferedExperience(job),
                rewardItemId = tier.RewardItemId,
                rewardItemCount = tier.RewardItemCount
            };
            jobRecords[job.Id] = record;
            selectedJobId = job.Id;
            SetQuestProgressVisible(VillageQuestPage.FarmJob, visible: true);
            return Result(true, $"아르바이트 수락: {job.Title} ({record.quantity}개)");
        }

        public bool TryDeliverJob() => TryDeliverJob(selectedJobId);

        internal bool TryDeliverJob(string id)
        {
            if (Job != JobStatus.Active || selectedJobId != id)
                return Result(false, "진행 중인 아르바이트가 없어요.");
            var job = CurrentJobRule;
            if (!ActiveJobWindow)
            {
                ExpireJob();
                return Result(false, "아르바이트 납품 시간이 아니에요.");
            }
            var record = CurrentJob;
            var updated = Inventory.Copy();
            if (!updated.TryRemove(job.ItemId, record.quantity))
                return Result(false, "납품할 물품이 부족합니다.");
            RemoveDocument(updated, job.DocumentItemId);
            if ((record.gold > 0 && !updated.TryAdd(ItemIds.Gold, record.gold)) ||
                (record.rewardItemCount > 0 && !updated.TryAdd(record.rewardItemId, record.rewardItemCount)))
                return Result(false, "보상을 받을 소지품 공간이 부족합니다.");
            Inventory.ReplaceWith(updated);
            record.status = JobStatus.Completed;
            record.completions++;
            Career++;
            int earned = AddExperience(record.experience);
            string experience = earned > 0 ? $" · 경험치 {earned:N0}" : "";
            return Result(true, $"아르바이트 완료! {record.gold}G{experience} · 경력 +1");
        }

        private void ExpireJob()
        {
            CurrentJob.status = JobStatus.Failed;
            RemoveDocument(Inventory, CurrentJobRule.DocumentItemId);
        }

        private void ResetJobContracts()
        {
            foreach (var record in jobRecords.Values)
            {
                record.day = -1;
                record.status = JobStatus.None;
                record.quantity = record.gold = record.experience = 0;
                record.rewardItemId = null;
                record.rewardItemCount = 0;
            }
            selectedJobId = null;
        }

        private PartTimeJobSave[] ExportJobs() => jobRecords.Values.Select(record => record.Copy()).ToArray();

        private void RestoreJobs(CharacterSave save)
        {
            if (save.schema < JobRecordsSaveSchema)
            {
                var job = string.IsNullOrEmpty(Rules.LegacyJobId) ? null : Rules.FindJob(Rules.LegacyJobId);
                if (job != null && (save.career > 0 || save.lastJobDay >= 0 || save.jobStatus != (int)JobStatus.None))
                {
                    selectedJobId = job.Id;
                    jobRecords.Add(job.Id, new PartTimeJobSave
                    {
                        id = job.Id, day = save.lastJobDay, status = (JobStatus)save.jobStatus, completions = save.career,
                        quantity = save.jobRequirement, gold = save.jobReward, experience = save.jobExperience,
                        rewardItemId = save.jobRewardItemId, rewardItemCount = save.jobRewardItemCount
                    });
                }
            }
            else
            {
                var ids = new HashSet<string>(StringComparer.Ordinal);
                long completions = 0;
                foreach (var record in save.jobs ?? Array.Empty<PartTimeJobSave>())
                {
                    if (record == null || string.IsNullOrWhiteSpace(record.id) || !ids.Add(record.id) ||
                        record.day < -1 || record.day > Day || !Enum.IsDefined(typeof(JobStatus), record.status) ||
                        record.completions < 0 || record.completions > Career ||
                        record.quantity < 0 || record.quantity > 10000 || record.gold < 0 || record.gold > 10000 ||
                        record.experience < 0 || record.experience > 100000 || record.rewardItemCount < 0 ||
                        record.rewardItemCount > 10000 || record.rewardItemCount > 0 && !ItemCatalog.Contains(record.rewardItemId) ||
                        record.status == JobStatus.Active && (record.id != save.selectedJobId || record.quantity == 0 || record.day < Math.Max(1, Day - 1)))
                        throw new ArgumentException("Invalid part-time job record.");
                    completions += record.completions;
                    if (Rules.FindJob(record.id) != null)
                        jobRecords.Add(record.id, record.Copy());
                }
                if (completions > Career)
                    throw new ArgumentException("Invalid total part-time job career.");
                if (!string.IsNullOrEmpty(save.selectedJobId) && jobRecords.ContainsKey(save.selectedJobId))
                    selectedJobId = save.selectedJobId;
            }

            if (Job == JobStatus.Active && Minute >= CurrentJobRule.End)
                ExpireJob();
            // Several contracts may use the same document item.
            string activeDocument = Job == JobStatus.Active ? CurrentJobRule.DocumentItemId : null;
            foreach (var job in Rules.Jobs)
                if (job.DocumentItemId != activeDocument)
                    RemoveDocument(Inventory, job.DocumentItemId);
            if (Job == JobStatus.Active && save.schema < 3 && !string.IsNullOrEmpty(CurrentJobRule.DocumentItemId) &&
                Inventory.Count(CurrentJobRule.DocumentItemId) == 0)
                Inventory.TryAdd(CurrentJobRule.DocumentItemId, 1);
        }
    }
}
