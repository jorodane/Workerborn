using System;
using System.Runtime.InteropServices;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    // Only speak the visible label of the hovered or keyboard-focused control.
    // Never narrate text entry, passwords, or chat history.
    internal sealed class UiNarrator : IDisposable
    {
        internal const string Preference = TitleSettingsView.Prefix + "Narration";
        private static UiNarrator active;
        private GameObject hovered, focused, target;
        private string last;
        private float ready;
        private bool enabled;
        internal static bool Available { get; private set; } = true;

        internal static void Preview()
        {
            if (active == null)
                return;
            active.SetEnabled(PlayerPrefs.GetInt(Preference) == 1);
            if (active.enabled)
                active.Say(Locale.Text("UI 읽어주기"));
        }

        internal void Observe(GameObject pointer, GameObject selection)
        {
            if (active != this)
            {
                active = this;
                SetEnabled(PlayerPrefs.GetInt(Preference) == 1);
            }
            if (!enabled || !Available)
                return;
            if (focused != selection || hovered != pointer)
            {
                target = selection != null && focused != selection ? selection : pointer;
                focused = selection;
                hovered = pointer;
                ready = Time.unscaledTime + .22f;
                last = null;
            }
            if (target == null || !target.activeInHierarchy || Time.unscaledTime < ready)
                return;
            ready = Time.unscaledTime + .2f;
            if (target.GetComponentInParent<TMP_InputField>() != null)
                return;
            var row = target.GetComponentInParent<PreferenceRowView>();
            var button = target.GetComponentInParent<Button>();
            string label = button != null ? button.GetComponentInChildren<TMP_Text>()?.text :
                target.GetComponentInChildren<TMP_Text>()?.text;
            if (row != null)
            {
                if (label == "‹") label = Locale.English ? "Decrease" : "이전 값";
                if (label == "›") label = Locale.English ? "Increase" : "다음 값";
                label = row.Description + (button != null ? ", " + label : "");
            }
            if (label == "▲") label = Locale.English ? "Page up" : "위로";
            if (label == "▼") label = Locale.English ? "Page down" : "아래로";
            if (string.IsNullOrWhiteSpace(label) || label == last)
                return;
            last = label;
            Say(label.Length > 180 ? label.Substring(0, 180) : label);
        }

        private void SetEnabled(bool value)
        {
            enabled = value;
            Available = true;
            last = null;
            if (!value)
                Stop();
            else
                Available = Open();
        }

        public void Dispose()
        {
            Stop();
            if (active == this)
                active = null;
        }

#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        // SAPI's ISpVoice works in the Windows player without System.Speech,
        // an external executable, or forwarding text to a network service.
        [DllImport("ole32.dll")]
        private static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, out IntPtr result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        private delegate int Speak(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string text, uint flags, IntPtr stream);
        private IntPtr handle;
        private Speak speak;

        private bool Open()
        {
            if (handle != IntPtr.Zero)
                return true;
            var cls = new Guid("96749377-3391-11D2-9EE3-00C04F797396");
            var iid = new Guid("6C44DF74-72B9-4992-A1EC-EF996E0422D4");
            if (CoCreateInstance(ref cls, IntPtr.Zero, 1, ref iid, out handle) < 0)
                return false;
            // IUnknown + ISpNotifySource + ISpEventSource, then ISpVoice.Speak.
            var method = Marshal.ReadIntPtr(Marshal.ReadIntPtr(handle), 20 * IntPtr.Size);
            speak = Marshal.GetDelegateForFunctionPointer<Speak>(method);
            return true;
        }

        private void Say(string text)
        {
            const uint asynchronous = 1, purge = 2, plainText = 16;
            if (speak != null && speak(handle, text, asynchronous | purge | plainText, IntPtr.Zero) < 0)
                Available = false;
        }

        private void Stop()
        {
            if (handle == IntPtr.Zero)
                return;
            Say("");
            Marshal.Release(handle);
            handle = IntPtr.Zero;
            speak = null;
        }
#elif UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX || UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX
        private System.Diagnostics.Process speech;
#if UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
        private const string Command = "/usr/bin/say";
        private const string Args = "";
#else
        private const string Command = "/usr/bin/espeak-ng";
        private const string Args = "--stdin";
#endif
        private bool Open() => System.IO.File.Exists(Command);
        private void Say(string text)
        {
            Stop();
            try
            {
                var start = new System.Diagnostics.ProcessStartInfo(Command, Args)
                {
                    UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true
                };
                speech = System.Diagnostics.Process.Start(start);
                using var input = speech.StandardInput;
                input.WriteLine(text);
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is System.IO.IOException || e is InvalidOperationException)
            {
                Available = false;
            }
        }

        private void Stop()
        {
            if (speech == null)
                return;
            try { if (!speech.HasExited) speech.Kill(); }
            catch (InvalidOperationException) { }
            speech.Dispose();
            speech = null;
        }
#else
        private bool Open() => false;
        private void Say(string text) { }
        private void Stop() { }
#endif
    }
}
