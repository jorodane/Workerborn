using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class ConversationWindowView : VillageWindowView, IPointerClickHandler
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
        private bool confirmingRebirth, confirmingEra, waitingForWorldReply, resumeGuideAfterReply;
        private UiActionView nextPage, goBack;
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
        private const float ChoiceGap = 8f;
        private const float MinimumChoiceWidth = 116f;
        private const int MaximumChoiceColumns = 4;
        private const float ChoiceOffset = 14f;
        private const float BubbleHeadGap = 16f;
        private const float JobCardGap = 14f;
        private const float HorizontalPadding = 16f;
        private const float VerticalPadding = 30f;
        private const float MaximumWidth = 504f;
        internal bool WalkLineVisible => IsOpen && seenSequenceLine == interaction?.SequenceLineRevision &&
            !HasMorePages && body.maxVisibleCharacters >= pageEnd;
        internal bool CanLeave => IsOpen && !Hud.DialogueExitBlocked && !waitingForWorldReply && (interaction?.WalkQuest != null ||
            !HasMorePages && interaction?.HasNextLine != true);

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            leave.onClick.AddListener(() => hud.TryLeaveDialogue());
            leave.transform.SetAsFirstSibling();
            DisableButtonSelection(leave);
            nextPage = Instantiate(dialogueChoice, navigation);
            nextPage.Bind("다음", () => TryAdvancePage());
            DisableButtonSelection(nextPage.GetComponent<Button>());
            goBack = Instantiate(dialogueChoice, navigation);
            goBack.Bind("돌아가기", () => TryReturnFromSmallTalk());
            DisableButtonSelection(goBack.GetComponent<Button>());
            lockedIcon = sharingIcon.sprite;
            sharing.onClick.AddListener(() =>
            {
                Hud.ToggleDialogueSharing();
                RefreshSharing();
            });
            DisableButtonSelection(sharing);
            body.overflowMode = TextOverflowModes.Page;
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
            else if (interaction.HasWalkLineToConfirm)
            {
                if (!Game.AdvanceWalkLine(interaction))
                    return false;
                Refresh();
            }
            else if (AdvanceSequence())
                Refresh();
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
            if (jobWasOpen != (Game.JobFor(npc)?.IsOpen(Game.State) == true) ||
                (interaction.IsPeer || interaction.WalkQuest != null) && seenConversationVersion != interaction.Version)
                Refresh();
            if (body.maxVisibleCharacters >= pageEnd)
                return;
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
            if (!interaction.IsPeer)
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
            float bubbleWidth = Mathf.Clamp(Mathf.Max(preferredTextWidth + HorizontalPadding * 2f, choiceWidth), 320f, MaximumWidth);
            float width = Mathf.Clamp(space.width - 24f, 1f, bubbleWidth);
            float availableTextWidth = Mathf.Max(1f, width - HorizontalPadding * 2f);
            if (textWidth != availableTextWidth)
            {
                textWidth = availableTextWidth;
                textHeight = Mathf.Clamp(body.GetPreferredValues(pageText, textWidth, Mathf.Infinity).y, 24f, 112f);
            }
            float replyHeight = ArrangeChoices(width, layout: false);
            float jobHeight = jobInfo.activeSelf ? ((RectTransform)jobInfo.transform).rect.height + JobCardGap : 0f;
            float below = visibleNavigation.Count > 0 ? ChoiceHeight * .5f : 0f;
            float proseHeight = VerticalPadding * 2f + textHeight;
            float height = Mathf.Min(proseHeight, Mathf.Max(1f, space.height - replyHeight - jobHeight - below - 32f));
            Rect.sizeDelta = new Vector2(width, height);
            speaker.rectTransform.anchoredPosition = Vector2.down * WorldNameplateView.SpeechRimInset(height);
            textArea.offsetMin = new Vector2(HorizontalPadding, VerticalPadding);
            textArea.offsetMax = new Vector2(-HorizontalPadding, -VerticalPadding);

            float left = space.xMin + width * .5f + 10f;
            float right = space.xMax - width * .5f - 10f;
            float bottom = space.yMin + height * .5f + below + 10f;
            float top = space.yMax - height * .5f - replyHeight - jobHeight - 18f;
            left = Mathf.Min(left, right);
            bottom = Mathf.Min(bottom, top);
            bool tracked = TryProjectSpeaker(out var speakerPoint, out var head);
            Vector2 point;
            if (tracked)
                point = new Vector2(Mathf.Clamp(speakerPoint.x, left, right),
                    Mathf.Clamp(speakerPoint.y + height * .5f + BubbleHeadGap, bottom, top));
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
            return Mathf.Min(maximum, Mathf.Max(MinimumChoiceWidth, (label != null ? label.GetPreferredValues(label.text).x : 0f) + 30f));
        }

        // Rows grow from the bubble upward. Each response keeps its natural
        // one-line width; only an explicitly authored newline makes two lines.
        private float ArrangeChoices(float width, bool layout)
        {
            float limit = Mathf.Max(1f, width);
            int first = 0;
            float y = ChoiceOffset;
            while (first < visibleChoices.Count)
            {
                int end = first;
                float rowWidth = 0f, rowHeight = ChoiceHeight;
                while (end < visibleChoices.Count && end - first < MaximumChoiceColumns)
                {
                    var button = visibleChoices[end];
                    float nextWidth = PreferredChoiceWidth(button, limit);
                    float added = nextWidth + (end > first ? ChoiceGap : 0f);
                    if (end > first && rowWidth + added > limit)
                        break;
                    rowWidth += added;
                    var label = button.GetComponentInChildren<TMP_Text>(true);
                    if (label != null && label.text.Contains("\n"))
                        rowHeight = Mathf.Max(rowHeight, label.GetPreferredValues(label.text).y + 10f);
                    end++;
                }
                if (layout)
                {
                    float x = -rowWidth * .5f;
                    for (int i = first; i < end; i++)
                    {
                        var button = visibleChoices[i];
                        float w = PreferredChoiceWidth(button, limit);
                        AnimateChoice(button, i, w, Vector2.down * ChoiceOffset,
                            new Vector2(x + w * .5f, y + rowHeight * .5f), rowHeight);
                        x += w + ChoiceGap;
                    }
                }
                y += rowHeight + ChoiceGap;
                first = end;
            }
            return visibleChoices.Count == 0 ? 0f : y - ChoiceGap;
        }

        private void LayoutChoices()
        {
            float stack = ArrangeChoices(Rect.rect.width, layout: true);
            float navWidth = Mathf.Min(164f, Mathf.Max(1f,
                (Rect.rect.width - ChoiceGap * (visibleNavigation.Count - 1)) / Mathf.Max(1, visibleNavigation.Count)));
            for (int i = 0; i < visibleNavigation.Count; i++)
                AnimateChoice(visibleNavigation[i], i, navWidth, Vector2.up * ChoiceOffset,
                    Vector2.right * ((i - (visibleNavigation.Count - 1) * .5f) * (navWidth + ChoiceGap)));
            if (jobInfo.activeSelf)
                ((RectTransform)jobInfo.transform).anchoredPosition = Vector2.up * (stack + JobCardGap);
        }

        private void AnimateChoice(RectTransform button, int index, float width, Vector2 start, Vector2 destination, float height = ChoiceHeight)
        {
            button.sizeDelta = new Vector2(width, height);
            float t = Mathf.Clamp01((Time.unscaledTime - choicesOpenedAt - index * .035f) / .25f);
            float remaining = t - 1f;
            float pop = 1f + remaining * remaining * (2.45f * remaining + 1.45f);
            button.localScale = Vector3.one * Mathf.LerpUnclamped(.18f, 1f, pop);
            button.anchoredPosition = Vector2.LerpUnclamped(start, destination, pop);
        }

        private void ShowPageChoices()
        {
            bool more = HasMorePages || (interaction?.WalkQuest != null
                ? interaction.HasWalkLineToConfirm && !interaction.WalkLineBlocked
                : interaction?.HasNextLine == true);
            bool finishedTyping = body.maxVisibleCharacters >= pageEnd;
            visibleChoices.Clear();
            visibleNavigation.Clear();
            bool changed = PresentChoice(leave.transform, CanLeave, visibleNavigation);
            changed |= PresentChoice(goBack.transform, smallTalkOpen && interaction?.HasSequence != true, visibleNavigation);
            changed |= PresentChoice(nextPage.transform, more && finishedTyping, visibleNavigation);
            for (int i = 0; i < replies.Count; i++)
                changed |= PresentChoice(replies[i].transform, !more && i < replyCount, visibleChoices);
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
                replies.Add(view);
            }
            var reply = replies[replyCount++];
            var label = reply.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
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
            speaker.text = npc.DisplayName;
            speaker.richText = false;
            body.richText = !interaction.IsPeer;
            leaveLabel.text = "대화 끝내기";
            var state = Game.State;
            var job = Game.JobFor(npc);
            jobWasOpen = job?.IsOpen(state) == true;
            seenConversationVersion = interaction.Version;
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
                ShowLine(presentedText, publish: false);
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
            ShowLine(response);
        }

        private void AddTopicChoices()
        {
            if (Game.AvailableQuestWalk(npc) is { } walk)
                Reply(walk.WalkAndTalk.ActionLabel, () =>
                {
                    Hud.CloseDialogue();
                    npc.RequestInteraction(Game.Worker);
                });
            bool shopOffered = false;
            foreach (var entry in Game.DialogueTopicsFor(npc))
            {
                var next = entry.Topic;
                if (next.action == DialogueAction.Greeting || next.SmallTalk != SmallTalkTopic.None || string.IsNullOrWhiteSpace(next.keyword) ||
                    (next == topic && next.action != DialogueAction.Shop))
                    continue;
                if (next.action == DialogueAction.Shop)
                {
                    shopOffered = true;
                    if (interaction.Partner == null || interaction.Partner.IsReplica ||
                        interaction.Partner.CharacterState.PersonalShopCatalog.Entries.Count == 0 &&
                        npc.Definition?.AcceptsPlayerSales != true)
                        continue;
                }
                Reply(next.keyword, () => SelectTopic(next));
            }
            if (!shopOffered && !Game.State.IsRefugeePartyBeforeCamp(VillagePrototype.SubjectId(npc)) &&
                interaction.Partner != null && !interaction.Partner.IsReplica &&
                interaction.Partner.CharacterState.PersonalShopCatalog.Entries.Count > 0)
                Reply("물건 보기", () => Hud.OpenShop(npc));
            if (HasSmallTalk(SmallTalkTopic.Wellbeing) || HasSmallTalk(SmallTalkTopic.Rumors))
                Reply("잡담 나누기", () =>
                {
                    smallTalkOpen = true;
                    Refresh();
                });
        }

        private void AddSmallTalkChoices()
        {
            AddSmallTalkChoice("안부 묻기", SmallTalkTopic.Wellbeing);
            AddSmallTalkChoice("주변 소문", SmallTalkTopic.Rumors);
        }

        internal bool TryReturnFromSmallTalk()
        {
            if (!IsOpen || !smallTalkOpen || interaction.HasSequence)
                return false;
            smallTalkOpen = false;
            Refresh();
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
                    if (s.CanMakeWish)
                        Reply("부족함 없이 살고 싶다", () => Game.PerformWorld(CampaignAction.MakeWish, VillagePrototype.SubjectId(npc)));
                    return prose;
                case DialogueAction.EraGuidance:
                    Reply(s.IsSkillLearned(SkillId.SoulGrowth) ? "시대 목표를 받는다" : "영혼의 성장과 시대 목표를 받는다",
                        () => RespondToWorld(CampaignAction.ReceiveEraGoal, resumeGuide: true));
                    return prose + (s.EraGoal != null ? $"\n<page>\n{s.EraGoal.title}\n{s.EraGoal.description}" : "");
                case DialogueAction.EraProposal:
                    if (s.CanSubmitEraGoal || s.EraGoalProposed)
                        Reply("시대 목표를 완료하고 다음 시대로", () => Game.CompleteEraGoal(npc));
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
                    return $"{prose}\n\n누적 납품  {s.TimberDelivered:N0}/{s.TimberRequired:N0}  ·  소지 목재 {owned:N0}";
                case DialogueAction.Job:
                    return JobResponse(s, prose);
                case DialogueAction.IntroQuest:
                    if (!s.CanClaimIntroQuest)
                        return prose;
                    Reply("보상을 받는다", () => Respond(() => Game.Perform(Game.State.TryClaimIntroQuest), "고생했어. 다음에 또 함께 일하자."));
                    return $"{prose}\n\n{r.IntroDescription}\n보상  {r.IntroGold} Gold  ·  AP {r.IntroAP}";
                case DialogueAction.Contribution:
                    if (s.CanConfirmExpansion)
                        Reply("확장 준비를 확인한다", () => RespondToWorld(CampaignAction.DonateGold));
                    else
                    {
                        if (s.ExpansionQuestActive && s.DonatedGold < s.ExpansionGoldRequired)
                        {
                            int gold = Math.Min(r.DonationGoldStep, s.ExpansionGoldRequired - s.DonatedGold);
                            Reply($"{gold} Gold 기부", () => RespondToWorld(CampaignAction.DonateGold),
                                s.Gold < gold ? $"{gold - s.Gold} Gold가 더 필요하다." : null);
                        }
                        if (s.ExpansionQuestActive && s.DonatedPotatoes < s.ExpansionItemsRequired)
                        {
                            int amount = Math.Min(r.DonationItemStep, s.ExpansionItemsRequired - s.DonatedPotatoes);
                            int missing = amount - s.Inventory.AvailableCount(r.DonationItemId);
                            Reply("물품을 기부한다", () => RespondToWorld(CampaignAction.DonateItems),
                                missing > 0 ? $"{ItemCatalog.Get(r.DonationItemId).Name} {missing}개가 더 필요하다." : null);
                        }
                    }
                    return $"{prose}\n\n{r.ExpansionDescription}\n자금 {s.DonatedGold:N0}/{s.ExpansionGoldRequired:N0} Gold\n" +
                        $"{ItemCatalog.Get(r.DonationItemId).Name} {s.DonatedPotatoes:N0}/{s.ExpansionItemsRequired:N0}";
                case DialogueAction.Rest:
                    if (!Game.CanEnterGuestRoom(npc))
                        return "여관 안에서 이야기해 주면 방을 안내해 줄게.";
                    Reply("내 방으로 들어간다", () => Game.EnterGuestRoom(npc));
                    string wake = Game.IsOnline ? "" : $"\n기상  {VillageClockView.TimeLabel(r.WakeMinute)}";
                    return $"{prose}{wake}\n\n방에서 침대를 눌러 잠을 청할 수 있다.";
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
                return "일터가 준비되면 여기에서 일자리를 안내합니다.";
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
                Reply("납품한다", () => Respond(() => Game.Perform(() => s.TryDeliverJob(job.Id)), "잘 받았어. 오늘 일은 여기까지야. 고마워."),
                    !jobWasOpen ? "지금은 납품 시간이 아니다." :
                    s.Inventory.AvailableCount(job.ItemId) < record.quantity ? "납품할 물품이 부족하다." : null);
            else if (!closed && jobWasOpen)
                Reply("일을 맡는다", () => Respond(() => Game.Perform(() => s.TryAcceptJob(job.Id)),
                    string.IsNullOrEmpty(job.DocumentItemId) ? "마감 시간 전에 다시 와 줘." : "계약서를 챙겨 가. 마감 시간 전에 다시 와 줘."),
                    s.HasOtherActiveJob(job.Id) ? "먼저 맡은 일을 마쳐야 한다." : null);
            return closed ? "오늘 일은 마감했어. 내일 다시 들러 줘." : prose;
        }

        private string RebirthResponse(VillageState s, string prose)
        {
            if (confirmingRebirth || confirmingEra)
            {
                string text = (confirmingEra ? "시대 전환" : "일반 환생") + "\n이번 생의 레벨·능력치·소지품·장비·골드가 초기화됩니다." +
                    $"\n\n스킬 랭크·AP {s.AP}·아르바이트 경력 {s.Career}회는 유지됩니다.";
                if (confirmingEra)
                    Reply("다음 시대로 간다", Game.AdvanceEra);
                else
                    Reply("다음 생을 준비한다", Game.Rebirth);
                return confirmingEra ? text + $"\n\n마을이 {s.Era + 1}시대로 넘어갑니다." : text;
            }

            Reply("일반 환생", () => { confirmingRebirth = true; Refresh(); }, s.CanRebirth ? null : "아직 환생할 때가 아니다.");
            if (Game.IsOnline)
                Reply("공동 환생", Game.AdvanceEra);
            else
                Reply("시대 전환", () => { confirmingEra = true; Refresh(); }, s.CanAdvanceEra ? null : "먼저 시대 목표를 달성해야 한다.");
            return $"{prose}\n\n현재 {s.Era}시대\n" + (s.CanRebirth
                ? "일반 환생 가능"
                : $"일반 환생까지 인게임 {Math.Ceiling(s.RebirthMinutesLeft / 60d):N0}시간") +
                (s.CanAdvanceEra ? "\n시대 퀘스트를 완료했습니다." : "\n시대 퀘스트가 진행 중입니다.");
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
