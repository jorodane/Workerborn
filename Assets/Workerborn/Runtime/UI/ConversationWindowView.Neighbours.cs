using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed partial class ConversationWindowView
    {
        private enum NeighbourPage { Main, Tastes, Recommend, Greeting, Thinking }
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
                speechPaper = speaker.transform.parent.Find("Dialogue bubble")?.GetComponent<Image>();
                if (speechPaper != null) usualPaper = speechPaper.color;
            }
            if (speechPaper != null) speechPaper.color = interaction.Invited ? new Color32(190, 240, 231, 255) : usualPaper;
        }

        private void NeighbourChoices(VillageState state)
        {
            var resident = npc as MarketKeeper;
            if (interaction.Counter >= 0)
                Reply("거래하기", () => Hud.OpenShop(npc));
            if (resident == null)
            {
                systemNotice = npc.IsRemotePlayer;
                ShowLine(interaction.CounterLine, false);
                return;
            }
            int who = resident.Neighbour;
            int shop = state.CustomerAt(who, Game.LegendPlayerId);
            var market = state.Town?.market;
            bool sameVisit = shop >= 0 && (visitorShop < 0 ||
                visitorShop == shop && visitStart == market.visits[who].departed);
            if (!sameVisit && !waitingForWorldReply && (ShowingCustomerChoice || neighbourPage == NeighbourPage.Recommend))
            {
                neighbourPage = NeighbourPage.Main;
                neighbourReply = null;
                smallTalkOpen = false;
            }
            visitorShop = shop;
            if (shop >= 0) visitStart = market.visits[who].departed;
            string line = neighbourReply ?? (interaction.Counter >= 0 ? interaction.CounterLine :
                shop >= 0 ? shop switch
                {
                    0 => "아침부터 제대로 못 먹었어. 뭐 좀 골라 줄래?",
                    1 => "갈아입을 옷을 사러 왔어. 어떤 게 내게 잘 어울릴까?",
                    _ => "부엌에서 쓸 만한 걸 찾고 있어. 잠깐 봐 줄래?"
                } : who switch
                {
                    0 => "밭을 한 바퀴 돌고 나니 해가 벌써 저만큼이야.",
                    1 => "어제 본 발자국을 따라가 봤더니 냇가에서 뚝 끊기더라.",
                    2 => "물동이를 내려놔도 어깨가 묵직하네. 잠깐 쉬었다 갈까?",
                    3 => "귀를 기울여 봐. 쇠를 다루고 나면 한동안 망치 소리가 남아.",
                    4 => "바늘에 실 꿰는 게 이렇게 어려웠나? 잠깐 먼 데 좀 보고 와야겠어.",
                    _ => "마침 잘 만났어. 잠깐 얘기할까?"
                });
            if (ShowingCustomerChoice)
            {
                if (!waitingForWorldReply)
                {
                    string decision = neighbourPage == NeighbourPage.Greeting ? "거래하기" :
                        !market.CanBuy(who, offered) ||
                        MarketState.Preference(who, shop, state.Day, state.Date) != offered ? "다시 고르기" : "구매하기";
                    ShowCustomerChoice(decision);
                }
                ShowLine(line, false);
                return;
            }
            if (neighbourPage == NeighbourPage.Recommend && shop >= 0)
            {
                for (int j = 0; j < 2; j++)
                {
                    int item = 2 * shop + j;
                    string quote = state.RecommendCommand(who, item);
                    Reply($"{MarketState.Name(item)}  {market.Price(item):N0} G", () => Offer(who, item, quote),
                        market.Available(item) <= 0 ? "진열대에 남은 물건이 없다." : null);
                    var row = replies[replyCount - 1].transform;
                    row.Find("Answer number").gameObject.SetActive(false);
                    row.GetComponentInChildren<TMP_Text>(true).margin = new Vector4(30, 0, 6, 0);
                    var icon = row.Find("Product")?.GetComponent<Image>();
                    if (icon == null)
                    {
                        icon = VillageUiElements.Panel("Product", row, 7, 9, 24, 24, Color.white, false);
                        icon.preserveAspect = true;
                    }
                    icon.sprite = Game.Settings.FindItem(MarketState.Items[item])?.Icon;
                    icon.gameObject.SetActive(icon.sprite != null);
                }
            }
            else if (neighbourPage == NeighbourPage.Tastes)
            {
                Ask("좋아하는 음식", NeighbourTopic.Meal);
                Ask("좋아하는 옷 색깔", NeighbourTopic.Colour);
                Ask("즐겨 쓰는 살림살이", NeighbourTopic.Utensils);
            }
            else
            {
                if (shop >= 0) Reply("판촉하기", () => GoTo(NeighbourPage.Recommend, "어떤 게 좋을까?"));
                Ask("안부 묻기", NeighbourTopic.CatchUp);
                Ask("주변 소문", NeighbourTopic.Rumour);
                if (market != null) Ask("요즘 유행", NeighbourTopic.Fashion);
                if (state.Neighbours[who].Familiar)
                {
                    if (who < MarketState.People.Length)
                        Reply("취향 묻기", () => GoTo(NeighbourPage.Tastes, "내가 좋아하는 거? 어떤 게 궁금해?"));
                    else Ask("취향 묻기", NeighbourTopic.Pastime);
                }
            }
            ShowLine(line, false);

            void Ask(string label, NeighbourTopic topic) =>
                Reply(label, () => AskNeighbour(who, topic));
        }

        private void GoTo(NeighbourPage page, string response)
        {
            neighbourReply = response;
            neighbourPage = page;
            smallTalkOpen = page is NeighbourPage.Tastes or NeighbourPage.Recommend;
            Refresh();
        }

        private void Offer(int who, int item, string quote)
        {
            if (Game.State.CustomerAt(who, Game.LegendPlayerId) != item / 2 ||
                Game.State.RecommendCommand(who, item) != quote || Game.State.Town.market.Available(item) <= 0)
            { Refresh(); return; }
            offered = item;
            offerCommand = quote;
            decideAt = Time.unscaledTime + 1.55f;
            GoTo(NeighbourPage.Thinking, $"{MarketState.Name(item)}… 잠깐 볼게.");
        }

        // This is the other person's selection. Never bind it to a player input.
        private void ShowCustomerChoice(string decision)
        {
            if (customerChoice == null)
            {
                customerChoice = VillageUiElements.Panel("Customer choice", choices, 0, 0, 246, 42, Color.white, false);
                var rect = customerChoice.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
                customerChoice.sprite = dialogueChoice.GetComponent<Image>().sprite;
                customerChoice.type = Image.Type.Sliced;
                customerCaption = VillageUiElements.Label("Selection", rect, dialogueChoice.GetComponentInChildren<TMP_Text>(true),
                    0, 0, 246, 42, 17, new Color32(21, 57, 65, 255));
                customerCaption.richText = false;
                customerCaption.alignment = TextAlignmentOptions.Center;
                customerCaption.raycastTarget = false;
                customerCaption.margin = Vector4.zero;
                customerChoice.gameObject.SetActive(false);
            }
            customerCaption.text = $"{npc.DisplayName}   ·   {decision}";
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
            int shop = state.CustomerAt(who, Game.LegendPlayerId);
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
                GoTo(NeighbourPage.Recommend, "다른 것도 좀 볼까?");
                return true;
            }
            saleBonus = state.Town.market.Price(offered) * VillageState.PromotionPercent / 100m;
            SendNeighbourCommand(offerCommand, offered);
            return true;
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
            if (!success && response != VillageState.OtherChoice && response != VillageState.OverBudget)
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
                GoTo(success ? NeighbourPage.Main : NeighbourPage.Recommend, response);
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
        }
    }
}
