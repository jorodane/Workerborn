using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed partial class ConversationWindowView : VillageWindowView, IPointerClickHandler
    {
        [SerializeField] private TMP_Text speaker;
        [SerializeField] private TMP_Text body;
        [SerializeField] private RectTransform textArea;
        [SerializeField] private RectTransform choices;
        [SerializeField] private RectTransform navigation;
        [SerializeField] private Button leave;
        [SerializeField] private TMP_Text leaveLabel;
        [SerializeField] private UiActionView dialogueChoice;
        [SerializeField] private Button sharing;
        [SerializeField] private Image sharingIcon;
        [SerializeField] private Sprite unlockedIcon;
        [SerializeField] private GameObject jobInfo;
        [SerializeField] private TMP_Text jobTitle;
        [SerializeField] private TMP_Text jobDetails;
        [SerializeField, Min(1f)] private float charactersPerSecond = 70f;

        private readonly List<UiActionView> replies = new List<UiActionView>();
        private readonly List<RectTransform> visibleChoices = new List<RectTransform>();
        private readonly List<RectTransform> visibleNavigation = new List<RectTransform>();
        private VillageInteractable npc;
        private ConversationInteraction interaction;
        private DialogueTopicDefinition topic;
        private bool atOpening, smallTalkOpen;
        internal bool AwaitingWorldReply => waitingForWorldReply;
        private bool systemNotice;
        private bool confirmingRebirth, confirmingEra, waitingForWorldReply, resumeGuideAfterReply;
        private UiActionView nextPage, goBack, previousAnswers, nextAnswers;
        private TMP_Text answerCounter;
        private int answerPage;
        private const int AnswersPerPage = 9;
        private bool TrailSpeech => interaction?.WalkQuest?.WalkAndTalk.CheckpointAt(interaction.WalkCheckpoint)?.Trail.Length > 1;
        private int AnswerPages => (replyCount + AnswersPerPage - 1) / AnswersPerPage;
        private Sprite lockedIcon;
        private int replyCount;
        private string presentedText, followUp;
        private string laidOutText;
        private string[] passages = Array.Empty<string>();
        private int passage;
        // Completion belongs to a deliberate exit on the last page. A forced
        // close (lost target, scene change, interrupted conversation) is not consent.
        private Action completeOnLeave;
        internal bool ShowingFireLocation => IsOpen && topic?.action == DialogueAction.Ignition &&
            completeOnLeave != null && !HasMorePages;

        internal void Leave()
        {
            if (!CanLeave) return;
            if (completeOnLeave != null) completeOnLeave();
            else Hud.CloseDialogue(animate: true);
        }

        private bool HasMorePages => page < pageCount || passage + 1 < passages.Length;
        private Vector2 measuredTextSize;
        private float preferredTextWidth, textWidth, textHeight;
        private float lineStarted, choicesOpenedAt;
        private int page, pageCount, pageStart, pageEnd;
        private int advancedFrame = -1;
        private bool jobWasOpen;
        private int seenConversationVersion;
        private int seenSequenceLine;
        private const float ChoiceHeight = 36f;
        private const float ChoiceGap = 10f;
        private Image namePlate, bondIcon;
        private UiHoverHint bondHint;
        private const float MinimumChoiceWidth = 142f;
        private const int MaximumChoiceColumns = 3;
        private const float ChoiceOffset = 14f;
        private const float BubbleHeadGap = 16f;
        private const float JobCardGap = 26f;
        private const float HorizontalPadding = 21f;
        private const float VerticalPadding = 32f;
        private const float MaximumWidth = 504f;
        internal bool WalkLineVisible => IsOpen && seenSequenceLine == interaction?.SequenceLineRevision &&
            !HasMorePages && body.maxVisibleCharacters >= pageEnd;
        internal bool CanLeave => IsOpen && !Hud.DialogueExitBlocked && !waitingForWorldReply && (interaction?.WalkQuest != null ||
            !HasMorePages && interaction?.HasNextLine != true);

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            leave.onClick.AddListener(Leave);
            leave.transform.SetAsFirstSibling();
            DisableButtonSelection(leave);
            nextPage = Instantiate(dialogueChoice, navigation);
            nextPage.Bind("다음", () => TryAdvancePage());
            DisableButtonSelection(nextPage.GetComponent<Button>());
            goBack = Instantiate(dialogueChoice, navigation);
            goBack.Bind("돌아가기", () => TryReturnFromSmallTalk());
            DisableButtonSelection(goBack.GetComponent<Button>());
            choices.anchorMin = choices.anchorMax = new Vector2(.5f, 0);
            navigation.anchorMin = navigation.anchorMax = new Vector2(.5f, 1);
            choices.anchoredPosition = navigation.anchoredPosition = Vector2.zero;
            choices.pivot = navigation.pivot = new Vector2(.5f, .5f);
            previousAnswers = Pager("◀", -1);
            nextAnswers = Pager("▶", 1);
            answerCounter = Instantiate(body, choices);
            answerCounter.text = "";
            answerCounter.alignment = TextAlignmentOptions.Center;
            answerCounter.raycastTarget = false;
            answerCounter.color = Color.white;
            answerCounter.fontSize = 16;
            answerCounter.rectTransform.anchorMin = answerCounter.rectTransform.anchorMax = new Vector2(.5f, .5f);
            answerCounter.rectTransform.sizeDelta = new Vector2(74, 32);
            answerCounter.gameObject.SetActive(false);
            Round(leave, hud.Library.closeGlyph, "대화 끝내기", new Color32(204, 84, 66, 255));
            Round(goBack.GetComponent<Button>(), hud.Library.backGlyph, "돌아가기", new Color32(64, 115, 128, 255));
            namePlate = VillageUiElements.Panel("Name plate", speaker.transform.parent, 12, -15, 110, 36,
                new Color32(46, 70, 87, 255), false);
            namePlate.transform.SetSiblingIndex(speaker.transform.GetSiblingIndex());
            Bevel(namePlate);
            speaker.alignment = TextAlignmentOptions.Left;
            speaker.enableAutoSizing = true;
            speaker.fontSizeMin = 12;
            speaker.fontSizeMax = 18;
            speaker.textWrappingMode = TextWrappingModes.NoWrap;
            speaker.margin = Vector4.zero;
            speaker.rectTransform.anchorMin = speaker.rectTransform.anchorMax = Vector2.up;
            speaker.rectTransform.pivot = new Vector2(0, .5f);
            bondIcon = VillageUiElements.Panel("Relationship", speaker.transform.parent, 0, 0, 24, 24, Color.white);
            bondHint = bondIcon.gameObject.AddComponent<UiHoverHint>();
            Bevel(nextPage.GetComponent<Image>());
            lockedIcon = sharingIcon.sprite;
            sharing.onClick.AddListener(() =>
            {
                Hud.ToggleDialogueSharing();
                RefreshSharing();
            });
            DisableButtonSelection(sharing);
            body.overflowMode = TextOverflowModes.Page;

            UiActionView Pager(string glyph, int step)
            {
                var control = Instantiate(dialogueChoice, choices);
                control.Bind(glyph, () =>
                {
                    answerPage = Mathf.Clamp(answerPage + step, 0, AnswerPages - 1);
                    ShowPageChoices();
                });
                DisableButtonSelection(control.GetComponent<Button>());
                control.gameObject.SetActive(false);
                return control;
            }

            void Round(Button button, Sprite glyph, string hint, Color color)
            {
                var image = button.GetComponent<Image>();
                image.sprite = hud.Library.roundButton;
                image.type = Image.Type.Simple;
                image.color = color;
                var label = button == leave ? leaveLabel : button.GetComponentInChildren<TMP_Text>(true);
                label.enabled = false;
                label.text = hint;
                var icon = VillageUiElements.Panel("Symbol", button.transform, 0, 0, 17, 17, Color.white, false);
                icon.sprite = glyph;
                icon.preserveAspect = true;
                var rect = icon.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
                rect.anchoredPosition = Vector2.up * 2;
                var tip = button.GetComponent<UiHoverHint>() ?? button.gameObject.AddComponent<UiHoverHint>();
                tip.Text = hint;
            }
        }

        private void Bevel(Image image)
        {
            image.sprite = Hud.Library.replyPlate;
            image.type = Image.Type.Sliced;
#if UNITY_2021_1_OR_NEWER
            image.pixelsPerUnitMultiplier = 2.2f;
#endif
        }

        private void LayoutHeading(float free)
        {
            int who = systemNotice || interaction.IsPeer || npc.IsRemotePlayer || interaction.HasSequence &&
                interaction.LineActor == Game.Worker ? -1 : NeighbourNote.Index(speaker.text);
            float extra = who >= 0 ? 57 : 30;
            float width = Mathf.Clamp(speaker.preferredWidth + extra + 2, 80, Mathf.Max(80, free - 22));
            if (npc.Role == VillageRole.Guide && !systemNotice)
                namePlate.color = new Color32(58, 91, 109, 255);
            namePlate.rectTransform.sizeDelta = new Vector2(width, 36);
            speaker.rectTransform.anchoredPosition = new Vector2(27, -1);
            speaker.rectTransform.sizeDelta = new Vector2(width - extra, 28);
            bondIcon.gameObject.SetActive(who >= 0);
            if (who < 0) return;
            var note = Game.State.Neighbours[who];
            Hud.Library.ShowBond(bondIcon, note.Bond);
            bondHint.Text = $"{speaker.text}  ·  {note.Relation}";
            bondIcon.rectTransform.anchoredPosition = new Vector2(width - 23, 11);
        }

        internal string SharingHint(Vector2 pointer)
        {
            if (!IsOpen || !sharing.isActiveAndEnabled ||
                !RectTransformUtility.RectangleContainsScreenPoint((RectTransform)sharing.transform, pointer) ||
                Game.Targeting?.UiAt(pointer) != sharing.gameObject)
                return null;
            return interaction.Shared ? "대화 공유 끄기" : "대화 공유";
        }

        public void Open(VillageInteractable target, DialogueAction? requestedTopic = null) => Hud.OpenDialogue(target, requestedTopic);

        internal void OpenTopic(ConversationInteraction current, DialogueTopicDefinition selected, bool alreadySpeaking = false)
        {
            interaction = current;
            npc = current.Target;
            ResetNeighbourDialogue();
            presentedText = followUp = null;
            waitingForWorldReply = resumeGuideAfterReply = false;
            confirmingRebirth = confirmingEra = false;
            advancedFrame = -1;
            seenSequenceLine = -1;
            topic = selected;
            smallTalkOpen = false;
            atOpening = selected == null || selected.action == DialogueAction.Greeting;
            visibleChoices.Clear();
            visibleNavigation.Clear();
            leave.gameObject.SetActive(false);
            nextPage.gameObject.SetActive(false);
            goBack.gameObject.SetActive(false);
            foreach (var reply in replies)
                reply.gameObject.SetActive(false);
            Refresh();
            if (alreadySpeaking)
            {
                // The shot opens mid-sentence. Start the reading timer
                // after the reveal, with the whole line already visible.
                body.maxVisibleCharacters = pageEnd;
                ShowPageChoices();
            }
        }

        private void SelectTopic(DialogueTopicDefinition next)
        {
            if (!Game.IsDialogueTopicAvailable(npc, next))
            {
                Refresh();
                return;
            }
            atOpening = false;
            smallTalkOpen = false;
            topic = next;
            if (next.action == DialogueAction.Shop)
            {
                Hud.OpenShop(npc);
                return;
            }
            presentedText = followUp = null;
            confirmingRebirth = confirmingEra = false;
            Refresh();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                TryAdvancePage();
        }

        internal bool TryAdvancePage(bool pagingOnly = false)
        {
            if (npc == null || !IsOpen || Hud.HasQuantityPrompt || (pagingOnly && pageCount < 2 && passages.Length < 2))
                return false;
            if (advancedFrame == Time.frameCount)
                return true;
            if (interaction.WalkQuest != null && seenSequenceLine != interaction.SequenceLineRevision)
            {
                Refresh();
                advancedFrame = Time.frameCount;
                return true;
            }
            if (body.maxVisibleCharacters < pageEnd)
                body.maxVisibleCharacters = pageEnd;
            else if (page < pageCount)
            {
                page++;
                MeasurePage(restart: true);
            }
            else if (passage + 1 < passages.Length)
            {
                DisplayPassage(passage + 1);
                LayoutBubble();
                MeasurePage(restart: true);
            }
            else if (TrailSpeech) return false;
            else if (interaction.HasWalkLineToConfirm)
            {
                if (!Game.AdvanceWalkLine(interaction))
                    return false;
                Refresh();
            }
            else if (AdvanceSequence())
                Refresh();
            else if (!pagingOnly && !ShowingCustomerChoice && replyCount == 0 && !smallTalkOpen && CanLeave)
                Leave();
            else
                return false;
            ShowPageChoices();
            advancedFrame = Time.frameCount;
            return true;
        }

        private void Update()
        {
            if (npc == null || !IsOpen)
                return;
            if (TickNeighbourDialogue()) return;
            if (jobWasOpen != (Game.JobFor(npc)?.IsOpen(Game.State) == true) ||
                (interaction.IsPeer || interaction.WalkQuest != null) && seenConversationVersion != interaction.Version)
                Refresh();
            if (body.maxVisibleCharacters >= pageEnd)
            {
                if (TrailSpeech && HasMorePages && Time.unscaledTime - lineStarted > 2.6f) TryAdvancePage(true);
                return;
            }
            body.maxVisibleCharacters = Mathf.Min(pageEnd,
                pageStart + Mathf.FloorToInt((Time.unscaledTime - lineStarted) * charactersPerSecond));
            if (body.maxVisibleCharacters >= pageEnd)
                ShowPageChoices();
        }

        private void ShowLine(string text, bool publish = true)
        {
            bool newLine = presentedText != text;
            if (newLine)
            {
                answerPage = 0;
                presentedText = text;
                // Give TMP one authored passage at a time. Its own overflow
                // pages can change on resize without changing our sizing input.
                string line = text ?? string.Empty;
                passages = !interaction.IsPeer && line.Contains("<page>")
                    ? line.Split(new[] { "<page>" }, StringSplitOptions.None)
                    : new[] { line };
                DisplayPassage(0);
                if (publish)
                {
                    interaction.PresentLine(interaction.Partner, text);
                    if (topic != null && followUp == null)
                        interaction.PlayLineGesture(interaction.Partner, topic.Gesture, topic.PointTargetId, 1.8f);
                    else
                        interaction.StopLineGesture();
                }
            }
            LayoutBubble();
            if (newLine || body.rectTransform.rect.size != measuredTextSize)
                MeasurePage(restart: newLine);
            ShowPageChoices();
        }

        private void DisplayPassage(int index)
        {
            passage = index;
            page = pageCount = 1;
            body.pageToDisplay = 1;
            body.text = passages.Length > 1 ? passages[index].Trim() : passages[index];
            if (!interaction.IsPeer && !systemNotice)
                GameAudio.Speak(speaker.text, body.text);
        }

        private void MeasurePage(bool restart)
        {
            measuredTextSize = body.rectTransform.rect.size;
            int visible = body.maxVisibleCharacters;
            body.maxVisibleCharacters = int.MaxValue;
            body.ForceMeshUpdate();
            var info = body.textInfo;
            pageCount = Mathf.Max(1, info.pageCount);
            page = Mathf.Clamp(page, 1, pageCount);
            body.pageToDisplay = page;
            if (info.pageCount > 0 && info.characterCount > 0)
            {
                var range = info.pageInfo[page - 1];
                pageStart = Mathf.Clamp(range.firstCharacterIndex, 0, info.characterCount);
                pageEnd = Mathf.Clamp(range.lastCharacterIndex + 1, pageStart, info.characterCount);
            }
            else
                pageStart = pageEnd = 0;
            body.maxVisibleCharacters = restart ? pageStart : Mathf.Clamp(visible, pageStart, pageEnd);
            lineStarted = Time.unscaledTime - (body.maxVisibleCharacters - pageStart) / charactersPerSecond;
        }

        private void LateUpdate()
        {
            if (npc == null)
                return;
            if (IsClosing)
            {
                bool tracked = TryProjectSpeaker(out var origin, out _);
                SetMotionOrigin(tracked, origin);
                return;
            }
            LayoutBubble();
            if (IsOpen && body.rectTransform.rect.size != measuredTextSize)
            {
                MeasurePage(restart: false);
                ShowPageChoices();
            }
            LayoutChoices();
        }

        private void SetMotionOrigin(bool tracked, Vector2 point)
        {
            SetOpeningOrigin(tracked ? point - (Rect.anchoredPosition + Hud.CanvasRect.rect.center) : (Vector2?)null);
        }

        private bool TryProjectSpeaker(out Vector2 point, out Vector3 head)
        {
            var actor = interaction.LineActor;
            // The current speaker can be another party member or the player.
            var subject = npc;
            if (actor != null && !actor.TryGetComponent(out subject))
            {
                head = actor.ConversationNamePosition;
                return PickupNames.TryProject(Game, Hud.CanvasRect, actor.StandingPosition, head, out point, out _);
            }
            head = subject.NamePosition;
            return PickupNames.TryProject(Game, Hud.CanvasRect, subject.transform.position, head, out point, out _);
        }

        private void LayoutBubble()
        {
            Rect canvas = Hud.CanvasRect.rect;
            Rect space = canvas;
            string pageText = body.text ?? string.Empty;
            if (laidOutText != pageText)
            {
                laidOutText = pageText;
                preferredTextWidth = body.GetPreferredValues(pageText).x;
                textWidth = 0f;
            }
            int desiredColumns = Mathf.Min(replyCount, MaximumChoiceColumns);
            float choiceWidth = 0f;
            for (int i = 0; i < desiredColumns; i++)
                choiceWidth += PreferredChoiceWidth(replies[i].GetComponent<RectTransform>(), MaximumWidth) + (i == 0 ? 0f : ChoiceGap);
            for (int i = desiredColumns; i < replyCount; i++)
                choiceWidth = Mathf.Max(choiceWidth, PreferredChoiceWidth(replies[i].GetComponent<RectTransform>(), MaximumWidth));
            float bubbleWidth = Mathf.Clamp(Mathf.Max(preferredTextWidth + HorizontalPadding * 2f, choiceWidth), 358f, MaximumWidth);
            float width = Mathf.Clamp(space.width - 24f, 1f, Hud.Recommending ? 490f : bubbleWidth);
            float availableTextWidth = Mathf.Max(1f, width - HorizontalPadding * 2f);
            if (textWidth != availableTextWidth)
            {
                textWidth = availableTextWidth;
                textHeight = Mathf.Clamp(body.GetPreferredValues(pageText, textWidth, Mathf.Infinity).y, 24f, 112f);
            }
            float replyHeight = ArrangeChoices(width, layout: false);
            float jobHeight = jobInfo.activeSelf ? ((RectTransform)jobInfo.transform).rect.height + JobCardGap : 0f;
            float below = 0;
            float proseHeight = VerticalPadding * 2f + textHeight;
            float height = Mathf.Min(proseHeight, Mathf.Max(1f, space.height - replyHeight - jobHeight - below - 32f));
            Rect.sizeDelta = new Vector2(width, height);
            textArea.offsetMin = new Vector2(HorizontalPadding, VerticalPadding);
            textArea.offsetMax = new Vector2(-HorizontalPadding, -VerticalPadding);

            float left = space.xMin + width * .5f + 10f;
            float right = space.xMax - width * .5f - 10f;
            float bottom = space.yMin + height * .5f + replyHeight + below + 10f;
            float top = space.yMax - height * .5f - jobHeight - 24f;
            left = Mathf.Min(left, right);
            bottom = Mathf.Min(bottom, top);
            bool tracked = TryProjectSpeaker(out var speakerPoint, out var head);
            Vector2 point;
            if (tracked)
                point = new Vector2(Mathf.Clamp(speakerPoint.x, left, right),
                    Mathf.Clamp(speakerPoint.y + height * .5f + BubbleHeadGap + replyHeight, bottom, top));
            else
            {
                // Camera-space XY keeps its sign even as the speaker passes
                // behind the lens, where perspective projection would mirror it.
                var camera = Game.WorldCamera.transform;
                var bearing = camera.InverseTransformDirection(head - camera.position);
                var edge = SpeechBubbleLayout.AtEdge(bearing.x, bearing.y, left, right, bottom, top);
                point = new Vector2(edge.X, edge.Y);
            }
            Rect.anchoredPosition = point - canvas.center;
            SetMotionOrigin(tracked, speakerPoint);
        }

        private static float PreferredChoiceWidth(RectTransform button, float maximum)
        {
            var label = button.GetComponentInChildren<TMP_Text>(true);
            return Mathf.Min(maximum, Mathf.Max(MinimumChoiceWidth, (label != null ? label.GetPreferredValues(label.text).x : 0f) + 68f));
        }

        private float ArrangeChoices(float width, bool layout)
        {
            if (Hud.Recommending) return Hud.RecommendationHeight;
            if (visibleChoices.Count == 0) return 0;
            int columns = Mathf.Min(MaximumChoiceColumns, Mathf.Max(1, Mathf.FloorToInt(width / 146f)));
            if (visibleChoices.Count == 4 && columns == 3) columns = 2;
            int rows = (visibleChoices.Count + columns - 1) / columns;
            const float rowHeight = 46f;
            float bottom = ChoiceOffset + rows * (rowHeight + ChoiceGap);
            bool paged = AnswerPages > 1;
            if (layout)
            {
                for (int i = 0; i < visibleChoices.Count; i++)
                {
                    int row = i / columns;
                    int count = Mathf.Min(columns, visibleChoices.Count - row * columns);
                    float cell = Mathf.Min(254, (width + ChoiceGap) / count);
                    var center = new Vector2((i % columns - (count - 1) * .5f) * cell,
                        -ChoiceOffset - rowHeight / 2 - row * (rowHeight + ChoiceGap));
                    AnimateChoice(visibleChoices[i], i, cell - ChoiceGap, Vector2.zero, center, rowHeight);
                }
                if (paged)
                {
                    float y = -bottom - 16;
                    answerCounter.rectTransform.anchoredPosition = new Vector2(0, y);
                    AnimateChoice((RectTransform)previousAnswers.transform, 0, 42, Vector2.zero, new Vector2(-60, y), 32);
                    AnimateChoice((RectTransform)nextAnswers.transform, 0, 42, Vector2.zero, new Vector2(60, y), 32);
                }
            }
            return bottom + (paged ? 36 : 0);
        }

        private void LayoutChoices()
        {
            if (Hud.Recommending) Hud.PlaceRecommendation(Rect);
            ArrangeChoices(Rect.rect.width, true);
            float x = Rect.rect.width * .5f - 12;
            foreach (var control in visibleNavigation)
            {
                bool pageButton = control == nextPage.transform;
                float w = pageButton ? 68 : 34;
                control.anchorMin = control.anchorMax = control.pivot = new Vector2(.5f, .5f);
                control.sizeDelta = new Vector2(w, pageButton ? 34 : 38);
                control.anchoredPosition = new Vector2(x - w * .5f, -3);
                x -= w + 6;
            }
            if (sharing.gameObject.activeSelf)
            {
                ((RectTransform)sharing.transform).anchoredPosition = new Vector2(x - Rect.rect.width * .5f - 13, -4);
                x -= 31;
            }
            LayoutHeading(x + Rect.rect.width * .5f);
            if (jobInfo.activeSelf)
                ((RectTransform)jobInfo.transform).anchoredPosition = Vector2.up * JobCardGap;
        }

        private void AnimateChoice(RectTransform button, int index, float width, Vector2 start, Vector2 destination, float height = ChoiceHeight)
        {
            button.sizeDelta = new Vector2(width, height);
            float t = Mathf.Clamp01((Time.unscaledTime - choicesOpenedAt - index * .035f) / .25f);
            float remaining = t - 1f;
            float pop = 1f + remaining * remaining * (2.45f * remaining + 1.45f);
            button.localScale = Vector3.one * Mathf.LerpUnclamped(.18f, 1f, pop);
            button.anchoredPosition = Vector2.LerpUnclamped(start, destination, pop);
            if (customerChoice != null && button == customerChoice.rectTransform) AnimatePress(button);
            else if (button.TryGetComponent<DialogueChoiceFeedback>(out var feedback)) feedback.Animate(button);
        }

        private void ShowPageChoices()
        {
            bool more = HasMorePages || (interaction?.WalkQuest != null
                ? interaction.HasWalkLineToConfirm && !interaction.WalkLineBlocked
                : interaction?.HasNextLine == true);
            bool finishedTyping = body.maxVisibleCharacters >= pageEnd;
            visibleChoices.Clear();
            visibleNavigation.Clear();
            bool back = smallTalkOpen && interaction?.HasSequence != true && !waitingForWorldReply;
            bool answers = !waitingForWorldReply && finishedTyping && !more && replyCount > 0;
            bool ending = !ShowingCustomerChoice && !TrailSpeech && CanLeave && !more && replyCount == 0 && !back;
            bool changed = PresentChoice(leave.transform, CanLeave && !ending, visibleNavigation);
            changed |= PresentChoice(goBack.transform, back, visibleNavigation);
            nextPage.GetComponentInChildren<TMP_Text>(true).text = ending ? "끝" : "다음";
            changed |= PresentChoice(nextPage.transform, !TrailSpeech && (more || ending) && finishedTyping, visibleNavigation);
            answerPage = Mathf.Clamp(answerPage, 0, Mathf.Max(0, AnswerPages - 1));
            bool pages = answers && AnswerPages > 1;
            previousAnswers.gameObject.SetActive(pages);
            nextAnswers.gameObject.SetActive(pages);
            answerCounter.gameObject.SetActive(pages);
            if (pages)
            {
                answerCounter.text = $"{answerPage + 1} / {AnswerPages}";
                previousAnswers.GetComponent<Button>().interactable = answerPage > 0;
                nextAnswers.GetComponent<Button>().interactable = answerPage + 1 < AnswerPages;
            }
            for (int i = 0; i < replies.Count; i++)
                changed |= PresentChoice(replies[i].transform, answers && i < replyCount && i / AnswersPerPage == answerPage, visibleChoices);
            if (customerChoice != null)
                changed |= PresentChoice(customerChoice.transform, ShowingCustomerChoice && finishedTyping && !more &&
                    !waitingForWorldReply, visibleChoices);
            if (changed)
                choicesOpenedAt = Time.unscaledTime;
            LayoutChoices();
        }

        private static bool PresentChoice(Transform choice, bool visible, List<RectTransform> visibleButtons)
        {
            bool changed = choice.gameObject.activeSelf != visible;
            if (changed)
                choice.gameObject.SetActive(visible);
            if (visible)
                visibleButtons.Add((RectTransform)choice);
            return changed;
        }

        private void Reply(string text, Action callback, string blockedReason = null)
        {
            if (replyCount == replies.Count)
            {
                var view = Instantiate(dialogueChoice, choices.transform);
                DisableButtonSelection(view.GetComponent<Button>());
                view.gameObject.SetActive(false);
                var caption = view.GetComponentInChildren<TMP_Text>(true);
                caption.alignment = TextAlignmentOptions.Center;
                caption.rectTransform.offsetMin = new Vector2(0, 4);
                caption.rectTransform.offsetMax = Vector2.zero;
                Bevel(view.GetComponent<Image>());
                view.gameObject.AddComponent<DialogueChoiceFeedback>();
                var disc = VillageUiElements.Panel("Choice number rim", view.transform, 0, 0, 25, 28,
                    new Color32(56, 90, 106, 255), false);
                disc.sprite = Hud.Library.roundButton;
                disc.rectTransform.anchorMin = disc.rectTransform.anchorMax = disc.rectTransform.pivot = new Vector2(0, .5f);
                disc.rectTransform.anchoredPosition = new Vector2(8, 2);
                var ordinal = Instantiate(caption,view.transform);
                ordinal.name = "Answer number";
                ordinal.text = (replyCount + 1).ToString();
                ordinal.margin = Vector4.zero;
                ordinal.color = Color.white;
                ordinal.fontSize = 14;
                ordinal.enableAutoSizing = false;
                ordinal.raycastTarget = false;
                ordinal.alignment = TextAlignmentOptions.Center;
                ordinal.rectTransform.anchorMin = ordinal.rectTransform.anchorMax = new Vector2(0,.5f);
                ordinal.rectTransform.pivot = new Vector2(0,.5f);
                ordinal.rectTransform.anchoredPosition = new Vector2(10, 3);
                ordinal.rectTransform.sizeDelta = new Vector2(21,30);
                replies.Add(view);
            }
            var reply = replies[replyCount++];
            bool trade = text is "판촉하기" or "같이 골라주기" or "거래하기";
            reply.GetComponent<Image>().color = trade ? new Color32(255, 214, 137, 255) : new Color32(255, 249, 226, 255);
            var button = reply.GetComponent<Button>();
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color32(229, 255, 249, 255);
            colors.pressedColor = new Color32(206, 231, 221, 255);
            colors.fadeDuration = .12f;
            button.colors = colors;
            var label = reply.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                label.margin = new Vector4(34, 0, 34, 0);
                label.alignment = TextAlignmentOptions.Center;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.enableAutoSizing = true;
                label.fontSizeMin = 10f;
                label.fontSizeMax = 18f;
            }
            reply.Bind(text, callback, blockedReason);
        }

        public override void Refresh()
        {
            if (npc == null)
                return;
            replyCount = 0;
            completeOnLeave = null;
            systemNotice = false;
            speaker.text = npc.DisplayName;
            speaker.richText = false;
            body.richText = !interaction.IsPeer;
            var state = Game.State;
            var job = Game.JobFor(npc);
            jobWasOpen = job?.IsOpen(state) == true;
            seenConversationVersion = interaction.Version;
            if (interaction.Counter >= 0 || npc is MarketKeeper)
            {
                jobInfo.SetActive(false);
                RefreshSharing();
                NeighbourChoices(state);
                return;
            }
            if (interaction.IsPeer || interaction.HasSequence)
            {
                jobInfo.SetActive(false);
                if (interaction.IsPeer)
                    Reply("메시지 입력", Hud.OpenConversationInput);
                RefreshSharing();
                if (!string.IsNullOrEmpty(interaction.SpeakerName))
                    speaker.text = interaction.SpeakerName;
                if (seenSequenceLine != interaction.SequenceLineRevision)
                {
                    seenSequenceLine = interaction.SequenceLineRevision;
                    presentedText = null;
                }
                ShowLine(interaction.IsPeer && string.IsNullOrEmpty(interaction.Line)
                    ? "메시지를 보내 대화를 시작하자." : interaction.Line, publish: false);
                return;
            }
            if (smallTalkOpen)
            {
                AddSmallTalkChoices();
                ShowLine(neighbourReply ?? presentedText, publish: neighbourReply != null);
                return;
            }
            if (atOpening && followUp == null && state.CampMorning && CampConversation(state))
            {
                jobInfo.SetActive(false);
                RefreshSharing();
                return;
            }
            if (atOpening && followUp == null)
            {
                var fallback = npc.Role switch
                {
                    VillageRole.NoticeBoard => DialogueAction.Job,
                    VillageRole.Guide when state.AwaitingIncarnation && !state.IsSkillLearned(SkillId.SoulGrowth) => DialogueAction.GuideSoulGrowth,
                    VillageRole.Guide when state.Life > 1 => DialogueAction.GuideAfter,
                    _ => DialogueAction.Greeting
                };
                topic = Game.OpeningDialogueTopic(npc, fallback);
            }
            interaction.SetStoryLock(topic?.Locked == true);
            RefreshSharing();
            string prose = topic?.text ?? string.Empty;
            var action = topic?.action ?? DialogueAction.Greeting;
            bool available = atOpening || Game.IsDialogueTopicAvailable(npc, topic);
            jobInfo.SetActive(followUp == null && available && action == DialogueAction.Job && job?.IsAvailable(state) == true);

            if (followUp != null)
            {
                ShowLine(followUp);
                return;
            }

            if (!available)
            {
                ShowLine(prose);
                return;
            }

            if (npc.Role == VillageRole.Guide && action is (DialogueAction.Greeting or DialogueAction.GuideAfter or DialogueAction.GuideSoulGrowth))
            {
                if (state.AwaitingIncarnation)
                {
                    if (state.Life > 1)
                    {
                        Reply("이 모습 그대로 환생", Game.ConfirmIncarnation);
                        Reply("새로운 모습으로 환생", Game.OpenIncarnationEditor);
                    }
                    else
                        Reply("캐릭터 생성", Game.OpenIncarnationEditor);
                }
                if (atOpening)
                    AddTopicChoices();
                ShowLine(prose);
                return;
            }

            string response = TopicResponse(action, state, prose);
            if (atOpening && completeOnLeave == null)
                AddTopicChoices();
            ShowLine(response, publish: !systemNotice);
        }

        private bool CampConversation(VillageState state)
        {
            var camp = state.Camp;
            string id = VillagePrototype.SubjectId(npc);
            void Offer(string label, string key, string reason = null) =>
                Reply(label, () => RespondToWorld(CampaignAction.HelpCamp, key), reason);
            if (id == "campwoodcutter")
            {
                if (!camp.hunting)
                {
                    Reply("내가 가야 해?", () =>
                    {
                        replyCount = 0;
                        Offer("다녀올게", "hunt");
                        ShowLine("나야 사슴이랑 달리기 한번 하고 싶지. 근데 어젯밤 불씨가 두 번이나 죽을 뻔했거든. 내가 땔감을 맡을게. 부탁한다.");
                    });
                    Offer("다녀올게", "hunt");
                    ShowLine("어젯밤에 잠깐 눈을 떴는데, 언덕 너머로 사슴 떼가 지나가더라. 내 단검을 빌려줄게. 두 마리만 잡아 올 수 있을까?");
                }
                else if (!camp.reported)
                {
                    Offer("사슴 고기 건네기", "report", state.Inventory.AvailableCount(CampProjects.Meat) < 4 ?
                        "사슴 고기 네 덩이가 필요하다." : null);
                    ShowLine("내가 주워 온 가지는 불 옆에 쌓아 뒀어. 사슴은 찾았어?");
                }
                else return false;
            }
            else if (id == "campcook" && camp.reported)
            {
                if (!camp.barracks)
                {
                    Offer("같이 짓자", "barracks");
                    ShowLine("어젯밤엔 네 번을 깼어. 돌아누울 때마다 누가 떨고 있더라. 오늘은 기둥을 세우고 천을 씌워서 넷 다 바람을 피하자.");
                }
                else if (camp.ReadyForLight && !camp.logging)
                {
                    Offer("도끼 받기", "logging");
                    ShowLine("여기 봐. 눈을 녹이고 풀을 키우고 싶어. 우선 밤에도 빛과 온기가 퍼지도록 가로등을 세우자. 내가 도끼 쓰는 법을 알려 줄게.");
                }
                else if (camp.installing) ShowLine("등잔에 불을 붙이는 중이야. 발밑이 조금씩 보이기 시작하지?");
                else if (camp.logging && camp.lamps == 0)
                {
                    Offer("목재 건네기", "light", state.Inventory.AvailableCount(ItemIds.Timber) >= CampProjects.Wood ?
                        null : "도끼로 통나무를 패서 목재 세 개를 모으자.");
                    ShowLine("기둥부터 세우고 불을 밝히자. 목재는 구했어?");
                }
                else if (camp.lamps == 0) ShowLine(camp.Built ? "이제 니브도 좀 도와주겠어?" : "막사 옆에 기둥이랑 천을 챙겨 뒀어. 내가 이쪽을 잡을게.");
                else return false;
            }
            else if (id == "camphunter" && camp.reported && !camp.CookingDone)
            {
                if (!camp.kitchen)
                {
                    Offer("같이 해 보자", "kitchen");
                    ShowLine("도마에서 칼 소리가 날 때마다 뜨거운 솥 옆을 비집고 지나가게 돼. 네가 세 가지를 끓여 볼래? 어디서 길이 엉키는지 옆에서 볼게.");
                }
                else ShowLine(camp.relocate ? camp.courses == 1 ? "도마에 칼 내려놓는 소리만 벌써 몇 번째야. 식재 상자를 바로 옆으로 옮겨 볼까?" :
                    "조금 전에도 뜨거운 국물이 찰랑했어. 식탁을 솥 가까이 옮기자." :
                    $"상자에서 재료를 꺼내 도마에서 썰고 물 300 mL랑 끓여 봐. {camp.CourseName} 한 그릇을 식탁에 놓아 줘.");
            }
            else return false;
            return true;
        }

        private void AddTopicChoices()
        {
            if (Game.AvailableQuestWalk(npc) is { } walk)
                Reply(walk.WalkAndTalk.ActionLabel, () =>
                {
                    Hud.CloseDialogue();
                    npc.RequestInteraction(Game.Worker);
                });
            bool canTrade = Game.State.CommerceOpen && interaction.Partner != null && !interaction.Partner.IsReplica &&
                (npc.Definition?.AcceptsPlayerSales == true || interaction.Partner.CharacterState.PersonalShopCatalog.Entries.Count > 0);
            bool shopOffered = false;
            foreach (var entry in Game.DialogueTopicsFor(npc))
            {
                var next = entry.Topic;
                if (next.action == DialogueAction.Greeting || next.SmallTalk != SmallTalkTopic.None || string.IsNullOrWhiteSpace(next.keyword) ||
                    (next == topic && next.action != DialogueAction.Shop) ||
                    next.action == DialogueAction.VillageLife && topic?.action == next.action && next.keyword == topic.keyword)
                    continue;
                if (next.action == DialogueAction.Shop)
                {
                    if (!canTrade || shopOffered) continue;
                    shopOffered = true;
                }
                Reply(next.action == DialogueAction.Shop ? "거래하기" : next.keyword, () => SelectTopic(next));
            }
            if (canTrade && !shopOffered && !Game.State.IsRefugeePartyBeforeCamp(VillagePrototype.SubjectId(npc)))
                Reply("거래하기", () => Hud.OpenShop(npc));
            if (CompanionIndex >= 0 || HasSmallTalk(SmallTalkTopic.Wellbeing) || HasSmallTalk(SmallTalkTopic.Rumors))
                Reply("대화하기", () =>
                {
                    smallTalkOpen = true;
                    Refresh();
                });
        }

        private void AddSmallTalkChoices()
        {
            int who = CompanionIndex;
            if (who >= 0)
            {
                void Ask(string label, NeighbourTopic kind) =>
                    Reply(label, () => AskNeighbour(who, kind));
                Ask("안부 묻기", NeighbourTopic.CatchUp);
                Ask("주변 소문", NeighbourTopic.Rumour);
                if (Game.State.Neighbours[who].Familiar && Game.State.Rules.FavouriteFoods.ContainsKey(who))
                    Ask("좋아하는 음식", NeighbourTopic.Meal);
                AddStoryChoice(who);
                return;
            }
            AddSmallTalkChoice("안부 묻기", SmallTalkTopic.Wellbeing);
            AddSmallTalkChoice("주변 소문", SmallTalkTopic.Rumors);
        }

        internal bool TryReturnFromSmallTalk()
        {
            if (!IsOpen || !smallTalkOpen || interaction.HasSequence)
                return false;
            GoTo(neighbourPage == NeighbourPage.Tastes ? NeighbourPage.Talk : NeighbourPage.Main, null);
            return true;
        }

        private bool HasSmallTalk(SmallTalkTopic kind) =>
            Game.SmallTalkLineFor(npc, kind) != null || Game.SmallTalkSequenceFor(interaction, kind).Topic != null;

        private void AddSmallTalkChoice(string label, SmallTalkTopic kind)
        {
            if (!HasSmallTalk(kind))
                return;
            Reply(label, () =>
            {
                var activityTopic = Game.SmallTalkLineFor(npc, kind);
                if (activityTopic != null)
                {
                    SelectTopic(activityTopic);
                    return;
                }
                var (sequence, reverse) = Game.SmallTalkSequenceFor(interaction, kind);
                if (sequence != null && interaction.SelectTopic(sequence, reverse) && AdvanceSequence())
                    Refresh();
            });
        }

        private bool AdvanceSequence()
        {
            if (!interaction.TryAdvanceLine(out var actor, out var line))
                return false;
            interaction.PlayLineGesture(actor, line, ConversationInteraction.GestureSeconds(line));
            return true;
        }

        private void RefreshSharing()
        {
            bool canShare = interaction.Partner != null && !interaction.StoryLocked;
            sharing.gameObject.SetActive(canShare);
            sharingIcon.sprite = interaction.Shared ? unlockedIcon : lockedIcon;
        }

        private string TopicResponse(DialogueAction action, VillageState s, string prose)
        {
            var r = s.Rules;
            switch (action)
            {
                case DialogueAction.CampWork:
                    Reply(s.CampFire != null ? "나뭇가지를 가져올게" : "캠프 마련을 돕는다", () => RespondToWorld(CampaignAction.AcceptCampWork, VillagePrototype.SubjectId(npc)));
                    return prose;
                case DialogueAction.Ignition:
                    if (s.CanLearnIgnition)
                        completeOnLeave = () => RespondToWorld(CampaignAction.LearnIgnition, VillagePrototype.SubjectId(npc));
                    return prose;
                case DialogueAction.CampSurvival:
                    if (VillagePrototype.SubjectId(npc) != s.Rules.Story?.campLeaderId) return prose;
                    if (s.CanReclaimFire && s.CanReceiveFuel)
                        completeOnLeave = () => RespondToWorld(CampaignAction.ReclaimFire, VillagePrototype.SubjectId(npc));
                    else if (s.CanDeferSupper)
                        completeOnLeave = () => RespondToWorld(CampaignAction.DeferSupper, VillagePrototype.SubjectId(npc));
                    else if (s.CanServeSupper)
                        Reply("수프를 나눠 준다", () => RespondToWorld(CampaignAction.ServeSupper, VillagePrototype.SubjectId(npc)));
                    return prose;
                case DialogueAction.Wish:
                    if (s.CanMakeWish && !s.ExtendedCamp)
                        Reply("부족함 없이 살고 싶다", () => Game.PerformWorld(CampaignAction.MakeWish, VillagePrototype.SubjectId(npc)));
                    return prose;
                case DialogueAction.EraGuidance:
                    Reply(s.IsSkillLearned(SkillId.SoulGrowth) ? "시대 목표를 받는다" : "영혼의 성장과 시대 목표를 받는다",
                        () => RespondToWorld(CampaignAction.ReceiveEraGoal, resumeGuide: true));
                    return prose;
                case DialogueAction.EraProposal:
                    if (s.ProjectReady && !s.Commissioned)
                    {
                        string terms = $"선금 {s.ProjectAdvance:N0} Gold 건네기";
                        Reply(terms, () => RespondToWorld(CampaignAction.CommissionWorks, VillagePrototype.SubjectId(npc)),
                            s.SpendableGold < s.ProjectAdvance ? $"선금이 {s.ProjectAdvance - s.SpendableGold:N0} Gold 모자란다." : null);
                        return prose;
                    }
                    if (s.ProjectReady && !s.EraMaterialsDelivered) return prose;
                    if (s.CanSubmitEraGoal || s.EraGoalProposed || s.ProjectReady)
                    {
                        string pay = s.ProjectReady ? $"잔금 {s.ProjectBalance:N0} Gold 건네기" : "다음 시대로";
                        if (!confirmingEra)
                        {
                            Reply(pay, () => { confirmingEra = true; Refresh(); },
                                s.CanSubmitEraGoal || s.EraGoalProposed ? null : "공사 잔금이 모자란다.");
                            return prose;
                        }
                        systemNotice = true;
                        speaker.text = "시대 전환 확인";
                        Reply("확인", () => Game.CompleteEraGoal(npc));
                        Reply("취소", () => { confirmingEra = false; Refresh(); });
                        return (s.ProjectReady ? $"잔금 {s.ProjectBalance:N0} Gold를 지불합니다.\n" : "") +
                            "시대를 넘기시겠습니까? 소지품·장비·골드와 마을 비축량이 초기화됩니다. 시설과 전설의 기록은 유지됩니다.";
                    }
                    return prose;
                case DialogueAction.Foundation:
                    var quest = r.Foundation;
                    if (quest == null)
                        return prose;
                    if (s.CanSelectFarmSite)
                        return s.CanAdvanceEra ? $"{Game.FarmSiteName}에 농장을 준비할게. 기억의 우물에서 시대를 넘길 수 있어." : "목재는 잘 받았어. 농장 후보지의 팻말을 살펴봐 줘.";
                    if (s.FoundationStage <= FarmFoundationStage.CollectingTimber && s.Inventory.Count(quest.DocumentItemId) == 0)
                        Reply("계약서를 받는다", () => RespondToWorld(CampaignAction.AcceptFoundation));
                    int owned = s.Inventory.AvailableCount(quest.TimberItemId);
                    if (s.FoundationStage == FarmFoundationStage.CollectingTimber)
                        Reply(s.CanConfirmTimberDelivery ? "납품 완료를 확인한다" : "목재를 납품한다",
                            () => RespondToWorld(CampaignAction.DeliverTimber),
                            s.CanConfirmTimberDelivery || owned > 0 ? null : "납품할 목재가 없다.");
                    return prose;
                case DialogueAction.Job:
                    return JobResponse(s, prose);
                case DialogueAction.IntroQuest:
                    if (!s.CanClaimIntroQuest)
                        return prose;
                    Reply("보상을 받는다", () => Respond(() => Game.Perform(Game.State.TryClaimIntroQuest), "고생했어. 다음에 또 함께 일하자."));
                    return prose;
                case DialogueAction.Contribution:
                    if (s.CanConfirmExpansion)
                        Reply("확장 준비를 확인한다", () => RespondToWorld(CampaignAction.DonateGold));
                    else
                    {
                        if (s.ExpansionQuestActive && s.DonatedGold < s.ExpansionGoldRequired)
                        {
                            int gold = Math.Min(r.DonationGoldStep, s.ExpansionGoldRequired - s.DonatedGold);
                            Reply($"{gold:N0} Gold 기부", () => RespondToWorld(CampaignAction.DonateGold),
                                s.Gold < gold ? $"{gold - s.Gold:N0} Gold가 더 필요하다." : null);
                        }
                        if (s.ExpansionQuestActive && s.DonatedPotatoes < s.ExpansionItemsRequired)
                        {
                            int amount = Math.Min(r.DonationItemStep, s.ExpansionItemsRequired - s.DonatedPotatoes);
                            int missing = amount - s.Inventory.AvailableCount(r.DonationItemId);
                            Reply("물품을 기부한다", () => RespondToWorld(CampaignAction.DonateItems),
                                missing > 0 ? $"{ItemCatalog.Get(r.DonationItemId).Name} {missing}개가 더 필요하다." : null);
                        }
                    }
                    return prose;
                case DialogueAction.Rest:
                    if (!Game.CanEnterGuestRoom(npc))
                        return npc.Definition.Speech.lodging;
                    Reply("내 방으로 들어간다", () => Game.EnterGuestRoom(npc));
                    return prose;
                case DialogueAction.Rebirth:
                    return RebirthResponse(s, prose);
                case DialogueAction.Legend:
                    var recent = Array.ConvertAll(s.Legend.founders, founder => founder.name);
                    string names = recent.Length > 0 ? "\n기록된 나무꾼  " + string.Join(", ", recent, 0, Math.Min(recent.Length, 6)) : "";
                    Reply("전설을 기록한다", () => RespondToWorld(CampaignAction.RecordLegend),
                        s.CanRecordLegend(Game.LegendPlayerId) ? null : s.HasFoundedLegend(Game.LegendPlayerId)
                            ? "이미 전설을 기록했다." : "아직 벌목 업적이 부족하다.");
                    Reply("시련을 마친다", () => RespondToWorld(CampaignAction.ProveLegend),
                        s.HasProvenLegend(Game.LegendPlayerId) ? "이미 시련을 마쳤다." :
                        !s.CanProveLegend(Game.LegendPlayerId) ? "지금 참가할 수 있는 시련이 없다." :
                        s.Inventory.AvailableCount(ItemIds.Timber) < r.LegendTrialTimber ? "시련에 필요한 목재가 부족하다." : null);
                    return $"벌목 업적  {s.LifetimeTimber:N0}/{r.LegendFoundingTimber:N0}\n" +
                        $"목재 {r.LegendTrialTimber:N0}개를 가져오면 시련을 마칠 수 있다. 남은 인정 인원 {s.LegendPlacesAvailable}명." + names;
                default:
                    return prose;
            }
        }

        private string JobResponse(VillageState s, string prose)
        {
            var job = Game.JobFor(npc);
            if (job == null)
                return prose;
            if (!job.IsAvailable(s))
            {
                if (npc.Role == VillageRole.NoticeBoard) return "아직 게시된 일감이 없습니다.";
                return npc.Definition.Speech?.notReady;
            }
            var record = s.JobRecord(job.Id);
            bool active = record?.status == JobStatus.Active;
            bool workedToday = record?.day == job.ScheduleDay(s);
            bool closed = workedToday && !active || job.HasEnded(s);
            jobTitle.text = job.Title;
            string status = active ? "진행 중" : closed ? "마감" : jobWasOpen ? "접수 중" : "접수 전";
            string progress = active ? $"{s.Inventory.AvailableCount(job.ItemId):N0}/{record.quantity:N0}" : $"{s.OfferedQuantity(job):N0}개";
            int gold = active ? record.gold : s.OfferedGold(job);
            int experience = s.ScaledExperience(active ? record.experience : s.OfferedExperience(job));
            var tier = s.OfferedTier(job);
            string rewardId = active ? record.rewardItemId : tier.RewardItemId;
            int rewardCount = active ? record.rewardItemCount : tier.RewardItemCount;
            string reward = rewardCount > 0 ? $"\n{ItemCatalog.Get(rewardId).Name} ×{rewardCount:N0}" : "";
            jobDetails.text = $"{VillageClockView.TimeLabel(job.Start)}–{VillageClockView.TimeLabel(job.End)}  ·  {status}\n" +
                $"{ItemCatalog.Get(job.ItemId).Name}  {progress}\n보수  {gold:N0} Gold  ·  경험치 {experience:N0}{reward}";

            if (npc.Role == VillageRole.NoticeBoard)
                return prose;
            if (active)
                Reply("납품한다", () => Respond(() => Game.Perform(() => s.TryDeliverJob(job.Id)), npc.Definition.Speech.workDone),
                    !jobWasOpen ? "지금은 납품 시간이 아니다." :
                    s.Inventory.AvailableCount(job.ItemId) < record.quantity ? "납품할 물품이 부족하다." : null);
            else if (!closed && jobWasOpen)
                Reply("일을 맡는다", () => Respond(() => Game.Perform(() => s.TryAcceptJob(job.Id)),
                    string.IsNullOrEmpty(job.DocumentItemId) ? npc.Definition.Speech.takeWork : npc.Definition.Speech.contract),
                    s.HasOtherActiveJob(job.Id) ? "먼저 맡은 일을 마쳐야 한다." : null);
            return closed ? npc.Definition.Speech.closed : prose;
        }

        private string RebirthResponse(VillageState s, string prose)
        {
            if (confirmingRebirth || confirmingEra)
            {
                systemNotice = true;
                speaker.text = confirmingEra ? "시대 전환 확인" : "환생 확인";
                string text = (confirmingEra ? "시대 전환" : "일반 환생") + "\n이번 생의 레벨·능력치·소지품·장비·골드가 초기화됩니다." +
                    $"\n\n스킬 랭크·AP {s.AP}·아르바이트 경력 {s.Career}회는 유지됩니다.";
                if (confirmingEra)
                    Reply("다음 시대로 간다", Game.AdvanceEra);
                else
                    Reply("다음 생을 준비한다", Game.Rebirth);
                return confirmingEra ? text + $"\n\n마을이 {s.Era + 1}시대로 넘어가며 비축량도 초기화됩니다." : text;
            }

            Reply("일반 환생", () => { confirmingRebirth = true; Refresh(); }, s.CanRebirth ? null : "아직 환생할 때가 아니다.");
            if (Game.IsOnline)
                Reply("공동 환생", Game.AdvanceEra);
            else
                Reply("시대 전환", () => { confirmingEra = true; Refresh(); }, s.CanAdvanceEra ? null : "먼저 시대 목표를 달성해야 한다.");
            return prose;
        }

        private void Respond(Func<bool> operation, string response)
        {
            if (operation())
                EndWith(response ?? Game.State.LastMessage);
        }

        private void RespondToWorld(CampaignAction action, string argument = null, bool resumeGuide = false)
        {
            if (!Game.IsOnline)
            {
                if (Game.PerformWorld(action, argument))
                {
                    if (resumeGuide)
                        ContinueGuide();
                    else
                        EndWith(Game.State.LastMessage);
                }
                return;
            }
            if (Game.AwaitingWorldCommand)
                return;
            waitingForWorldReply = true;
            resumeGuideAfterReply = resumeGuide;
            if (!Game.PerformWorld(action, argument))
                waitingForWorldReply = false;
            ShowPageChoices();
        }

        internal void FinishWorldReply(bool success, string response)
        {
            if (!waitingForWorldReply)
                return;
            waitingForWorldReply = false;
            if (npc is MarketKeeper || smallTalkOpen && CompanionIndex >= 0)
            {
                FinishNeighbourReply(success, response);
                return;
            }
            if (success && resumeGuideAfterReply)
                ContinueGuide();
            else if (success)
                EndWith(response);
            else
                ShowPageChoices();
        }

        private void ContinueGuide()
        {
            resumeGuideAfterReply = false;
            topic = null;
            atOpening = true;
            followUp = null;
            presentedText = null;
            Refresh();
        }

        private void EndWith(string response)
        {
            if (!IsOpen || !Hud.IsSpeakingWith(npc))
                return;
            if (string.IsNullOrEmpty(response))
            {
                Hud.CloseDialogue();
                return;
            }
            followUp = response;
            Refresh();
        }
    }
}
