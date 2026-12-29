using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed partial class ConversationWindowView
    {
        private enum NeighbourPage { Main, Talk, Tastes, Recommend, Greeting, Thinking }
        private NeighbourPage neighbourPage;
        private string neighbourReply;
        private int visitorShop = -1, offered = -1;
        private double visitStart;
        private string offerCommand;
        private float decideAt;
        private Image customerChoice;
        private TMP_Text customerCaption;
        private bool ShowingCustomerChoice => neighbourPage is NeighbourPage.Thinking or NeighbourPage.Greeting;
        private Image speechPaper;
        private Color usualPaper;
        private decimal saleBonus;
        private NeighbourNote priorNote;
        private int askedAbout;
        private int CompanionIndex => Game.State.TownActive ? NeighbourNote.Companion(npc?.Definition?.Id) : -1;

        private void ResetNeighbourDialogue()
        {
            neighbourPage = interaction.Invited ? NeighbourPage.Greeting : NeighbourPage.Main;
            neighbourReply = null;
            visitorShop = offered = -1;
            offerCommand = null;
            if (interaction.Invited) decideAt = Time.unscaledTime + 1.85f;
            if (speechPaper == null)
            {
                speechPaper = bubble.Backdrop;
                if (speechPaper != null) usualPaper = speechPaper.color;
            }
            if (speechPaper != null) speechPaper.color = interaction.Invited ? new Color32(212, 249, 235, 255) : usualPaper;
        }

        private int AtWork(VillageState state, int who)
        {
            int shop = state.CustomerAt(who, Game.LegendPlayerId);
            return shop >= 0 && Game.PlayerPoint.Within(state.WorkPoint(MarketState.Site(shop)), 3.25f) ? shop : -1;
        }

        private void NeighbourChoices(VillageState state)
        {
            var resident = npc as MarketKeeper;
            if (resident == null)
            {
                Reply("거래하기", () => Hud.OpenShop(npc));
                systemNotice = npc.IsRemotePlayer;
                ShowLine(interaction.CounterLine, false);
                return;
            }
            int who = resident.Neighbour;
            int shop = AtWork(state, who);
            var market = state.Town?.market;
            bool sameVisit = shop >= 0 && (visitorShop < 0 ||
                visitorShop == shop && visitStart == market.visits[who].departed);
            if (!sameVisit && !waitingForWorldReply && (ShowingCustomerChoice || neighbourPage == NeighbourPage.Recommend))
            {
                Hud.CloseRecommendation();
                neighbourPage = NeighbourPage.Main;
                neighbourReply = null;
                smallTalkOpen = false;
            }
            visitorShop = shop;
            if (shop >= 0) visitStart = market.visits[who].departed;
            string line = neighbourReply ?? (shop >= 0 ? VisitLine(who, shop, market.visits[who]) :
                state.Neighbours[who].RecallsStory(state.Day) ? ResidentStory.For(who).Reunion :
                interaction.Counter >= 0 ? interaction.CounterLine : who switch
                {
                    0 => "밭을 한 바퀴 돌고 나니 해가 벌써 저만큼이야.",
                    1 => "어제 본 발자국을 따라가 봤더니 냇가에서 뚝 끊기더라.",
                    2 => "물동이를 내려놔도 어깨가 묵직하네. 잠깐 쉬었다 갈까?",
                    3 => "귀를 기울여 보게. 쇠를 다루고 나면 한동안 망치 소리가 남지.",
                    4 => "바늘귀가 이렇게 작았나? 잠깐 먼 데 좀 보고 와야겠어.",
                    5 => "밀가루 묻은 손으로 머리를 또 쓸어 넘겼네. 나 좀 봐, 하얗지?",
                    6 => "실 한 타래가 모자라서 다녀오는 길이야.",
                    7 => "나무를 깎다 말고 나왔더니 소매에 대팻밥이 붙었네.",
                    8 => "말굽 소리가 들리면 자꾸 뒤를 돌아보게 돼.",
                    9 => "지금쯤 물이 빠졌을까? 모래톱을 좀 걷고 싶네.",
                    _ => "어제 바다에 뜬 달 봤어? 물결마다 달이 하나씩이더라."
                });
            if (ShowingCustomerChoice)
            {
                if (!waitingForWorldReply)
                {
                    string decision = neighbourPage == NeighbourPage.Greeting ? "추천 부탁하기" :
                        !market.CanBuy(who, offered) ||
                        market.WantedItem(who, state.Day, state.Date) != offered ? "다시 고르기" : "구매하기";
                    ShowCustomerChoice(decision);
                }
                ShowLine(line, false);
                return;
            }
            switch (neighbourPage)
            {
                case NeighbourPage.Tastes:
                    Ask("좋아하는 음식", NeighbourTopic.Meal);
                    Ask("좋아하는 옷 색깔", NeighbourTopic.Colour);
                    Ask("즐겨 쓰는 살림살이", NeighbourTopic.Utensils);
                    break;
                case NeighbourPage.Talk:
                    Ask("안부 묻기", NeighbourTopic.CatchUp);
                    Ask("주변 소문", NeighbourTopic.Rumour);
                    if (state.Neighbours[who].Familiar)
                    {
                        if (who < MarketState.People.Length)
                            Reply("취향 묻기", () => GoTo(NeighbourPage.Tastes, CustomerDialogue.Voices[who].Likes));
                        else Ask("취향 묻기", NeighbourTopic.Pastime);
                    }
                    AddStoryChoice(who);
                    break;
                case NeighbourPage.Main:
                    Reply("대화하기", () => GoTo(NeighbourPage.Talk, null));
                    if (interaction.Counter >= 0) Reply("거래하기", () => Hud.OpenShop(npc));
                    if (shop >= 0)
                        Reply(interaction.Invited ? "같이 골라주기" : "판촉하기", () => SelectStock(who, shop),
                            market.Available(shop * 2) + market.Available(shop * 2 + 1) == 0 ? "지금은 권할 물건이 없다." : null);
                    break;
                // Only the existing stock grid can supply a recommendation.
                case NeighbourPage.Recommend:
                    break;
            }
            ShowLine(line, false);
            void Ask(string label, NeighbourTopic topic) => Reply(label, () => AskNeighbour(who, topic));
        }

        private static string VisitLine(int who, int shop, MarketVisit visit)
        {
            var voice = CustomerDialogue.Voices[who];
            return voice.Style(visit) == ShoppingStyle.Browse ? voice.Browsing[shop] : voice.Request;
        }

        private void SelectStock(int who, int shop)
        {
            var state = Game.State;
            if (!Hud.IsCurrentDialogue(interaction) || AtWork(state, who) != shop ||
                state.Town.market.visits[who].departed != visitStart) { Refresh(); return; }
            int wanted = state.Town.market.WantedItem(who, state.Day, state.Date);
            GoTo(NeighbourPage.Recommend, CustomerDialogue.Voices[who].Hints[wanted]);
            if (!Hud.ChooseRecommendation(this, shop, who))
                GoTo(NeighbourPage.Main, null);
        }

        private void GoTo(NeighbourPage page, string response)
        {
            if (neighbourPage == NeighbourPage.Recommend) Hud.CloseRecommendation();
            neighbourReply = response;
            neighbourPage = page;
            smallTalkOpen = page is NeighbourPage.Talk or NeighbourPage.Tastes or NeighbourPage.Recommend;
            Refresh();
        }

        internal void Offer(int who, int item, string quote)
        {
            if (!Hud.IsCurrentDialogue(interaction) || neighbourPage != NeighbourPage.Recommend ||
                npc is not MarketKeeper person || person.Neighbour != who || (uint)item >= MarketState.Items.Length) return;
            if (AtWork(Game.State, who) != item / 2 || Game.State.RecommendCommand(who, item) != quote ||
                Game.State.Town.market.Available(item) <= 0)
            {
                Hud.ShowToast("가격과 남은 수량을 다시 살펴보자.");
                GoTo(NeighbourPage.Main, null);
                return;
            }
            offered = item;
            offerCommand = quote;
            decideAt = Time.unscaledTime + 1.55f;
            GoTo(NeighbourPage.Thinking, CustomerDialogue.Voices[who].Thinking);
        }

        // This is the other person's selection. Never bind it to a player input.
        private void ShowCustomerChoice(string decision)
        {
            if (customerChoice == null)
            {
                customerChoice = VillageUiElements.Panel("Customer choice", choices, 0, 0, 246, 42, Color.white, false);
                var rect = customerChoice.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
                Bevel(customerChoice);
                customerCaption = VillageUiElements.Label("Selection", rect, dialogueChoice.GetComponentInChildren<TMP_Text>(true),
                    0, 0, 246, 42, 17, new Color32(21, 57, 65, 255));
                var caption = customerCaption.rectTransform;
                caption.anchorMin = caption.pivot = Vector2.zero;
                caption.anchorMax = Vector2.one;
                caption.offsetMin = new Vector2(ChoicePadding, 0);
                caption.offsetMax = new Vector2(-ChoicePadding, 0);
                customerCaption.enableAutoSizing = true;
                customerCaption.fontSizeMin = 10f;
                customerCaption.fontSizeMax = 17f;
                customerCaption.richText = false;
                customerCaption.alignment = TextAlignmentOptions.Center;
                customerCaption.raycastTarget = false;
                customerCaption.margin = Vector4.zero;
                customerChoice.gameObject.SetActive(false);
            }
            string title = $"{npc.DisplayName}   ·   {decision}";
            if (customerChoice.gameObject.activeSelf && customerCaption.text != title)
                choicesOpenedAt = Time.unscaledTime;
            customerCaption.text = title;
        }

        private void AnimatePress(RectTransform button)
        {
            float phase = Mathf.InverseLerp(.73f, 0, decideAt - Time.unscaledTime);
            float press = Mathf.Sin(phase * Mathf.PI);
            button.localScale *= 1f - .1f * press;
            customerChoice.color = Color.Lerp(new Color32(178, 225, 218, 255), new Color32(241, 191, 97, 255), press);
        }

        private bool TickNeighbourDialogue()
        {
            if (npc is not MarketKeeper resident || waitingForWorldReply || !Hud.IsCurrentDialogue(interaction)) return false;
            int who = resident.Neighbour;
            var state = Game.State;
            int shop = AtWork(state, who);
            if (visitorShop != shop || shop >= 0 && state.Town.market.visits[who].departed != visitStart)
            {
                if (interaction.Invited && shop < 0 && neighbourReply == null) Hud.CloseDialogue(true);
                else GoTo(NeighbourPage.Main, null);
                return true;
            }
            if (!ShowingCustomerChoice || Time.unscaledTime < decideAt || Game.AwaitingWorldCommand) return false;
            if (neighbourPage == NeighbourPage.Greeting) { GoTo(NeighbourPage.Main, null); return true; }
            if (shop < 0 || shop != offered / 2) { GoTo(NeighbourPage.Main, null); return true; }
            if (state.RecommendCommand(who, offered) != offerCommand || state.Town.market.Available(offered) <= 0)
            {
                Hud.ShowToast("가격과 남은 수량을 다시 살펴보자.");
                GoTo(NeighbourPage.Main, CustomerDialogue.Voices[who].Another);
                return true;
            }
            saleBonus = state.Town.market.Price(offered) * VillageState.PromotionPercent / 100m;
            SendNeighbourCommand(offerCommand, offered);
            return true;
        }

        private void AddStoryChoice(int who)
        {
            var note = Game.State.Neighbours[who];
            if (note.CanAskOrigin)
                Reply("일을 시작한 계기", () => AskNeighbour(who, NeighbourTopic.Origin));
            else if (note.CanAskMemory)
                Reply(ResidentStory.For(who).FollowUp, () => AskNeighbour(who, NeighbourTopic.Memory));
        }

        private void AskNeighbour(int who, NeighbourTopic topic)
        {
            askedAbout = who;
            priorNote = Game.State.Neighbours[who];
            SendNeighbourCommand(Game.State.TalkCommand(who), (int)topic);
        }

        private void SendNeighbourCommand(string command, int value)
        {
            if (waitingForWorldReply || Game.AwaitingWorldCommand || !Hud.IsCurrentDialogue(interaction)) return;
            waitingForWorldReply = true;
            bool ok = Game.PerformWorld(CampaignAction.HelpCamp, command, value, interruptPlayer: false);
            if (!Game.IsOnline || !ok)
                FinishWorldReply(ok, Game.State.LastMessage);
            else ShowPageChoices();
        }

        private void FinishNeighbourReply(bool success, string response)
        {
            var voice = neighbourPage == NeighbourPage.Thinking && npc is MarketKeeper person ?
                CustomerDialogue.Voices[person.Neighbour] : null;
            if (!success && (voice == null || response != voice.Decline && response != voice.TooDear))
            {
                if (!string.IsNullOrWhiteSpace(response)) Hud.ShowToast(response);
                GoTo(NeighbourPage.Main, null);
                return;
            }
            if (neighbourPage == NeighbourPage.Thinking)
            {
                if (success)
                {
                    var market = Game.State.Town.market;
                    Hud.ShowToast($"판매 수당 +{market.SalePay:N0} G   ·   판촉 보너스 +{saleBonus:#,0.##} G");
                }
                GoTo(NeighbourPage.Main, response);
                return;
            }
            if (success && !priorNote.Equals(Game.State.Neighbours[askedAbout]))
                Hud.ShowToast($"{npc.DisplayName}  ·  마을 수첩에 기록했다.");
            if (npc is MarketKeeper) GoTo(neighbourPage, response);
            else
            {
                neighbourReply = response;
                Refresh();
            }
            var updated = Game.State.Neighbours[askedAbout];
            if (!priorNote.HasOrigin && updated.HasOrigin || !priorNote.HasMemory && updated.HasMemory)
            {
                var gesture = ResidentStory.For(askedAbout).Gesture;
                if (npc is MarketKeeper resident) resident.Respond(Game.Settings, gesture);
                else interaction.PlayLineGesture(interaction.Partner, gesture, null, 1.8f);
            }
        }
    }
}
