namespace Loupedeck.AgentDeckPlugin.Actions
{
    using System;
    using System.Globalization;
    using Loupedeck.AgentDeckPlugin.Helpers;

    public class SmartMeetingCommand : DeskCommandBase
    {
        public SmartMeetingCommand()
            : base("Smart Meeting", "Join upcoming calls + Notion /meet, then live mic mute toggle during the call.", "Desk & Calls")
        {
        }

        protected override void RunCommand(String actionParameter)
        {
            var monitor = this.DeskMonitor;
            if (monitor == null)
                return;

            var snap = monitor.Snapshot;
            var nowUtc = DateTimeOffset.UtcNow;

            // During a call: ALWAYS toggle mic mute (never auto-hang up!)
            if (snap.InCall)
            {
                monitor.ToggleMicMute();
                return;
            }

            // Starting soon (or started within last 10m): join link + Notion /meet
            var soon = monitor.GetStartingSoonMeeting(snap, nowUtc);
            if (soon != null)
            {
                monitor.JoinMeetingAndRecord(soon);
                return;
            }

            // Idle: if a meeting is within 15m and Notion recorder is enabled, start /meet; always refresh calendar
            if (snap.NextMeeting != null &&
                (snap.NextMeeting.StartUtc - nowUtc) <= TimeSpan.FromMinutes(15) &&
                this.Config.StartNotionRecorder)
            {
                monitor.JoinMeetingAndRecord(snap.NextMeeting);
            }

            monitor.TriggerCalendarRefresh();
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            var monitor = this.DeskMonitor;
            if (monitor == null)
            {
                return KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgDark, KeyTileRenderer.AccentMuted,
                    "MEETING", "NO CALLS", null, dimText: true);
            }

            var snap = monitor.Snapshot;
            var nowUtc = DateTimeOffset.UtcNow;

            // 1. In Call: show live mic state + remaining time badge
            if (snap.InCall)
            {
                Int32? minsLeft = null;
                if (snap.CurrentMeeting != null)
                {
                    var rem = snap.CurrentMeeting.EndUtc - nowUtc;
                    minsLeft = Math.Max(0, (Int32)Math.Ceiling(rem.TotalMinutes));
                }

                var lowTime = minsLeft.HasValue && minsLeft.Value <= 2;

                if (snap.IsMicMuted)
                {
                    var bg = lowTime ? KeyTileRenderer.BgError : KeyTileRenderer.BgCallMuted;
                    var accent = lowTime ? KeyTileRenderer.AccentRed : KeyTileRenderer.AccentMagenta;
                    var sub = minsLeft.HasValue ? $"{minsLeft.Value}m left" : "TAP UNMUTE";
                    return KeyTileRenderer.RenderKey(imageSize, bg, accent, "CALL", "MUTED", sub);
                }
                else
                {
                    var bg = lowTime ? KeyTileRenderer.BgWaiting : KeyTileRenderer.BgCallLive;
                    var accent = lowTime ? KeyTileRenderer.AccentAmber : KeyTileRenderer.AccentGreen;
                    var sub = minsLeft.HasValue ? $"{minsLeft.Value}m left" : "TAP MUTE";
                    return KeyTileRenderer.RenderKey(imageSize, bg, accent, "CALL", "MIC LIVE", sub);
                }
            }

            // 2. Starting Soon (within meetingLeadMinutes or started within last 10m)
            var soon = monitor.GetStartingSoonMeeting(snap, nowUtc);
            if (soon != null)
            {
                var until = soon.StartUtc - nowUtc;
                var header = until <= TimeSpan.Zero
                    ? "JOIN · NOW"
                    : $"JOIN · {Math.Max(1, (Int32)Math.Ceiling(until.TotalMinutes))}m";

                var bg = snap.PulsePhase ? KeyTileRenderer.BgWaitingPulse : KeyTileRenderer.BgWaiting;
                var sub = !String.IsNullOrWhiteSpace(soon.MeetingUrl)
                    ? (this.Config.StartNotionRecorder ? "MEET+NOTION" : "OPEN LINK")
                    : (this.Config.StartNotionRecorder ? "NOTION /MEET" : "TAP JOIN");

                return KeyTileRenderer.RenderKey(
                    imageSize, bg, KeyTileRenderer.AccentAmber,
                    header, soon.Title, sub);
            }

            // 3. Idle: show next meeting time or NO CALLS
            if (snap.NextMeeting != null)
            {
                var localTime = snap.NextMeeting.StartUtc.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
                return KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgDark, KeyTileRenderer.AccentMuted,
                    "NEXT", localTime, snap.NextMeeting.Title, dimText: true);
            }

            return KeyTileRenderer.RenderKey(
                imageSize, KeyTileRenderer.BgDark, KeyTileRenderer.AccentMuted,
                "MEETING", "NO CALLS", null, dimText: true);
        }
    }
}
