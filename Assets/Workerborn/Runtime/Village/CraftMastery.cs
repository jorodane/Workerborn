using System;

namespace Workerborn
{
    // Take one snapshot when the job starts. Only the authority commits work, using
    // its own current rank, order and shelf space. A batch never crosses a station step.
    internal readonly struct CraftMastery
    {
        internal readonly int Rank;
        internal bool Trails => Rank > 70;
        internal int Batch => Rank == 100 ? 6 : Rank > 90 ? 4 : Rank > 80 ? 3 : Rank > 70 ? 2 : 1;
        internal int Run => Rank > 50 ? int.MaxValue : Rank > 35 ? 3 : Rank > 30 ? 2 : 1;
        internal float Pace => Rank == 100 ? .10f : 1f - .0077f * (Rank - 1);
        internal CraftMastery(int rank) => Rank = Math.Clamp(rank, 1, SkillProgression.MaxRank);

        internal static SkillId? Skill(WorkOrder order) => order.Game switch
        {
            Craft.Sow when order.Id == Milestone.CutCloth => SkillId.Sewing,
            Craft.Stitch => SkillId.Sewing,
            Craft.Loom or Craft.Weave => SkillId.Weaving,
            Craft.Heat when order.Id == Milestone.Spin => SkillId.Weaving,
            Craft.Hone or Craft.Hammer => SkillId.Smithing,
            Craft.Strike or Craft.Scrub or Craft.Sow or Craft.Gather => SkillId.HandTools,
            _ => null
        };

        internal static int RankFor(VillageState state, WorkOrder order) =>
            Skill(order) is SkillId id ? state.RankOf(id) : 0;

        internal int Capacity(WorkOrder order, Settlement town)
        {
            if (town == null || order.Steps.Length != 0) return 1;
            int room = order.Id switch
            {
                Milestone.Mending => 9999 - town.mended,
                Milestone.WeaveRoll => 12 - town.fabric,
                Milestone.HoneTools => 3 - town.sharpened,
                Milestone.Chop => (int)Math.Ceiling((60 - town.wood) / (town.Has(Settlement.Axe) ? 8d : 4d)),
                Milestone.Forage => (int)Math.Ceiling((60 - town.food) / 6d),
                _ => 1
            };
            return Math.Clamp(room, 0, Batch);
        }

        internal static string Unit(Milestone id) => id switch
        {
            Milestone.Mending => "벌", Milestone.WeaveRoll => "필", Milestone.HoneTools => "자루", _ => "묶음"
        };

        private static readonly int[] milestones = { 11, 21, 31, 36, 41, 51, 61, 71, 81, 91, 100 };

        internal string Guide(SkillId id)
        {
            string current = Description(id);
            foreach (int rank in milestones)
            {
                if (rank <= Rank) continue;
                string next = new CraftMastery(rank).Description(id);
                if (next != current) return $"{current}\n\n랭크 {rank} · {next}";
            }
            return current;
        }

        private string Description(SkillId id)
        {
            string line = id switch
            {
                SkillId.Sewing when Rank <= 10 => "실 꿰기와 매듭부터 시작해, 천을 찌르고 당겨 한 땀씩 잇는다.",
                SkillId.Sewing when Rank <= 20 => "실과 매듭이 준비된다. 바늘을 찌르고 실을 당기자.",
                SkillId.Sewing when Rank is > 40 and <= 50 => "한 번에 세 땀을 꿰맨다. 솔기를 따라 끌면 더 길게 잇는다.",
                SkillId.Weaving when Rank <= 10 => "발판을 밟고 북을 보낸 뒤 바디를 당겨 다지고 돌려놓는다.",
                SkillId.Weaving when Rank <= 20 => "발판과 복귀는 자동이다. 북을 보낸 다음 바디를 당기자.",
                SkillId.Weaving when Rank <= 40 => "북을 보내면 바디가 씨실을 다져 한 줄을 완성한다.",
                SkillId.Weaving when Rank <= 60 => "길게 누르면 북이 왕복하며 연속으로 천을 짠다.",
                SkillId.Weaving => "한 번 눌러 천을 끝까지 짠다.",
                SkillId.KnifeWork when Rank <= 10 => "도마 오른쪽부터 칼을 댈 위치를 고른다.",
                SkillId.KnifeWork => $"첫 조각 너비로 최대 {Cuts}번 연달아 썬다. 직접 썰기도 가능하다.",
                SkillId.Smithing => Run == int.MaxValue ? "한 타점에서 한 면을 마치거나 한 자루를 연마한다." : $"정확한 타격이나 숫돌질을 최대 {Run}회 잇는다.",
                SkillId.Sewing => Run == int.MaxValue ? "한 번에 솔기 전체를 꿰맨다." : $"한 번에 {Run}땀을 꿰맨다.",
                _ => Run == int.MaxValue ? "첫 동작에 성공하면 남은 손작업을 이어 간다." : $"올바른 동작을 최대 {Run}회 잇는다."
            };
            if (Trails && id != SkillId.KnifeWork) line += $"\n반복 일감은 빈자리만큼 최대 {Batch}개씩 처리한다.";
            if (id == SkillId.KnifeWork && Rank == 100) line += "\n버섯과 고기를 한 번에 손질할 수 있다.";
            return line;
        }

        internal int Cuts => Rank > 50 ? 19 : Rank > 30 ? 5 : Rank > 20 ? 3 : Rank > 10 ? 2 : 1;
        internal int CutCount(int boundary, int width) =>
            boundary < 0 || boundary > 90 || width < 5 ? 0 : Math.Min(Cuts, (95 - boundary) / width);
    }
}
