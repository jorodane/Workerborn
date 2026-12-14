using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Workerborn
{
    // One listener per scene. This persistent, non-spatial mix belongs to the
    // local client and is independent of campaign time and multiplayer state.
    public sealed class GameAudio : MonoBehaviour
    {
        internal const string Music = TitleSettingsView.Prefix + "Music";
        internal const string Effects = TitleSettingsView.Prefix + "Effects";
        internal const string Interface = TitleSettingsView.Prefix + "Interface";
        internal const string Subtitles = TitleSettingsView.Prefix + "Subtitles";
        internal const string ClosedCaptions = TitleSettingsView.Prefix + "ClosedCaptions";
        internal const string CaptionSize = TitleSettingsView.Prefix + "CaptionSize";
        [SerializeField] private AudioClip score;
        [SerializeField] private AudioClip embers;
        [SerializeField] private AudioClip select;
        [SerializeField] private AudioClip gather;
        [SerializeField] private AudioClip trade;
        [SerializeField] private TMP_Text speech;
        [SerializeField] private TMP_Text sounds;
        private AudioSource music, fire, effects, buttons;
        private float speechUntil, soundUntil, nextItem;
        private readonly List<RaycastResult> hits = new List<RaycastResult>();
        private PointerEventData pointer;
        private static GameAudio current;
        private readonly UiNarrator narrator = new UiNarrator();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (Application.isBatchMode || VillageSession.BootDedicated || current != null)
                return;
            var player = Instantiate(Resources.Load<GameObject>("ClientAudio"));
            DontDestroyOnLoad(player);
        }

        private void Awake()
        {
            current = this;
            music = Source(score);
            fire = Source(embers);
            effects = Source(null);
            buttons = Source(null);
            Apply();
            music.Play();
            SceneManager.activeSceneChanged += SceneChanged;
            SceneChanged(default, SceneManager.GetActiveScene());
        }

        private void OnDestroy()
        {
            SceneManager.activeSceneChanged -= SceneChanged;
            narrator.Dispose();
            if (current == this)
                current = null;
        }

        private AudioSource Source(AudioClip loop)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop != null;
            source.clip = loop;
            source.spatialBlend = 0f;
            return source;
        }

        private void SceneChanged(Scene previous, Scene next)
        {
            pointer = null;
            speechUntil = soundUntil = 0f;
            speech.gameObject.SetActive(false);
            sounds.gameObject.SetActive(false);
            if (next.name == VillageSession.MenuScene)
            {
                fire.Play();
                SoundCaption("[모닥불 타는 소리]");
            }
            else
                fire.Stop();
        }

        internal static void Apply()
        {
            if (current == null)
                return;
            current.music.volume = Mathf.Clamp01(PlayerPrefs.GetInt(Music, 60) / 100f);
            current.fire.volume = current.effects.volume = Mathf.Clamp01(PlayerPrefs.GetInt(Effects, 80) / 100f);
            current.buttons.volume = Mathf.Clamp01(PlayerPrefs.GetInt(Interface, 70) / 100f);
        }

        internal static void PreviewEffect()
        {
            Apply();
            if (current != null)
                current.PlayItem(false);
        }

        internal static void Item(bool sale)
        {
            if (current != null && Time.unscaledTime >= current.nextItem)
                current.PlayItem(sale);
        }

        private void PlayItem(bool sale)
        {
            nextItem = Time.unscaledTime + .14f;
            effects.PlayOneShot(sale ? trade : gather);
            SoundCaption(sale ? "[동전 소리]" : "[아이템 획득]");
        }

        internal static void Speak(string speaker, string text)
        {
            if (current == null || string.IsNullOrEmpty(text) || PlayerPrefs.GetInt(Subtitles) == 0)
                return;
            current.Caption(current.speech, speaker + "   " + text);
            current.speechUntil = Time.unscaledTime + Mathf.Max(2.5f, ConversationInteraction.ReadingSeconds(text)) *
                TitleSettingsView.SpeechDuration;
        }

        private void SoundCaption(string description)
        {
            if (PlayerPrefs.GetInt(ClosedCaptions) == 0)
                return;
            Caption(sounds, Locale.Text(description));
            soundUntil = Time.unscaledTime + 1.9f;
        }

        internal static void PreviewCaption()
        {
            if (current == null)
                return;
            current.speech.gameObject.SetActive(false);
            current.sounds.gameObject.SetActive(false);
            Speak(Locale.Text("일꾼"), Locale.Text("잠깐 불 옆에서 쉬었다 갈까?"));
            current.SoundCaption("[모닥불 타는 소리]");
        }

        private void Caption(TMP_Text line, string text)
        {
            float scale = Mathf.Clamp(PlayerPrefs.GetInt(CaptionSize, 100), 75, 175) / 100f;
            line.fontSize = (line == speech ? 22f : 18f) * scale;
            line.text = text;
            var panel = (RectTransform)line.transform.parent;
            float width = Mathf.Min(line == speech ? 808f : 418f, ((RectTransform)transform).rect.width - 32f);
            width = Mathf.Max(240f, width);
            panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            line.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width - 24f);
            float height = Mathf.Clamp(line.GetPreferredValues(text, width - 24f, 0f).y + 16f, 42f, 300f);
            panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            line.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height - 4f);
            line.gameObject.SetActive(true);
        }

        private void LateUpdate()
        {
            if (Time.unscaledTime >= speechUntil && speech.gameObject.activeSelf)
                speech.gameObject.SetActive(false);
            if (Time.unscaledTime >= soundUntil && sounds.gameObject.activeSelf)
                sounds.gameObject.SetActive(false);
            var system = EventSystem.current;
            if (system == null)
                return;
            var module = system.currentInputModule as InputSystemUIInputModule;
            bool clicked = module?.leftClick?.action?.WasPressedThisFrame() == true;
            var point = module?.point?.action;
            GameObject pointed = null;
            if (point != null && (clicked || PlayerPrefs.GetInt(UiNarrator.Preference) == 1))
            {
                pointer ??= new PointerEventData(system);
                pointer.position = point.ReadValue<Vector2>();
                system.RaycastAll(pointer, hits);
                if (hits.Count > 0)
                    pointed = hits[0].gameObject;
                hits.Clear();
            }
            var focus = system.currentSelectedGameObject;
            bool submitted = module?.submit?.action?.WasPressedThisFrame() == true;
            var target = clicked ? pointed : submitted ? focus : null;
            if (target != null && target.GetComponentInParent<Button>() is { } button && button.IsInteractable())
                buttons.PlayOneShot(select);
            narrator.Observe(pointed, focus);
        }
    }
}
