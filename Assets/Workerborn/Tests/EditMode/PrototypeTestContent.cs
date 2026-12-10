namespace Workerborn.Tests
{
    // The original village is one authored content fixture. An empty runtime rule set
    // must be usable independently of these particular jobs and quests.
    internal static class PrototypeTestContent
    {
        internal static VillageRules Rules() => new VillageRules
        {
            InitialMinute = 480,
            JobId = "potato_delivery",
            LegacyJobId = "potato_delivery",
            GuidedIncarnation = true,
            JobTitle = "감자 납품",
            JobItemId = ItemIds.Potato,
            JobRequiresFoundation = true,
            JobTiers = new[] { new JobTier(0, 6, 45, 35), new JobTier(3, 10, 80, 60), new JobTier(8, 16, 140, 100) },
            WorldJobQuantity = 4,
            WorldJobGold = 30,
            WorldJobExperience = 20,
            IntroTitle = "마을의 새 일꾼",
            ExpansionTitle = "농장에 남긴 발자국",
            DonationItemId = ItemIds.Potato,
            LegendFoundingTimber = 100,
            LegendTrialTimber = 25,
            LegendRewardItem = ItemIds.LegendAxe
        };
    }
}
