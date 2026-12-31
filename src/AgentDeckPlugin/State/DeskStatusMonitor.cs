namespace Loupedeck.AgentDeckPlugin.State
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net.Http;
    using System.Text;
    using System.Text.Json;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using Loupedeck.AgentDeckPlugin.Helpers;

    public enum DaylineTileState
    {
        NotFound,
        Idle,
        UpcomingBreak,
        BreakDue,
        OnBreak,
        Focus
    }

    public sealed class CalendarMeetingEvent
    {
        public String Title { get; init; } = "Meeting";
        public DateTimeOffset StartUtc { get; init; }
        public DateTimeOffset EndUtc { get; init; }
        public String MeetingUrl { get; init; } = String.Empty;
    }

    public sealed class DeskStatusSnapshot
    {
        public Boolean InCall { get; init; }
        public Boolean IsMicMuted { get; init; }
        public Int32 MicInputVolume { get; init; } = 80;
        public Boolean DygmaConnected { get; init; }

        public CalendarMeetingEvent CurrentMeeting { get; init; }
        public CalendarMeetingEvent NextMeeting { get; init; }

        public DaylineTileState DaylineState { get; init; } = DaylineTileState.NotFound;
        public Int32 DaylineMinutes { get; init; }

        public Boolean FocusOn { get; init; }
        public Boolean PulsePhase { get; init; }
    }

    public sealed class DeskStatusMonitor : IDisposable
    {
        private static readonly Regex MeetingUrlRegex = new Regex(
            @"https?://(?:meet\.google\.com/[a-z0-9\-]+|[a-z0-9\-\.]*zoom\.us/(?:j|my|w)/[^\s""'<>]+|teams\.microsoft\.com/l/meetup-join/[^\s""'<>]+|[a-z0-9\-\.]*webex\.com/[^\s""'<>]+|whereby\.com/[^\s""'<>]+|cal\.com/video/[^\s""'<>]+|app\.gather\.town/[^\s""'<>]+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PmsetCallRegex = new Regex(
            @"audio-in|cameracapture|VDCAssistant|appleh13camerad|WebRTC|zoom\.us|CptHost|FaceTime|avconferenced.*(?:call|audio|video)|MSTeams|Microsoft Teams|Google Meet|Slack.*(?:huddle|call|audio|video)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private const String EventKitJxaScript = @"
ObjC.import('EventKit');
ObjC.import('Foundation');

function run(argv) {
  var status = $.EKEventStore.authorizationStatusForEntityType(0);
  if (status !== 3) {
    return JSON.stringify({ ok: false, status: status, events: [] });
  }
  var store = $.EKEventStore.alloc.init;
  var now = $.NSDate.date;
  var start = now.dateByAddingTimeInterval(-3600);
  var end = now.dateByAddingTimeInterval(43200);
  var pred = store.predicateForEventsWithStartDateEndDateCalendars(start, end, null);
  var rawEvents = store.eventsMatchingPredicate(pred);
  var out = [];
  if (rawEvents) {
    var count = rawEvents.count;
    for (var i = 0; i < count; i++) {
      var ev = rawEvents.objectAtIndex(i);
      if (ev.allDay) continue;
      if (ev.status === 3) continue;
      var title = ObjC.unwrap(ev.title) || 'Meeting';
      var startEpoch = ev.startDate.timeIntervalSince1970;
      var endEpoch = ev.endDate ? ev.endDate.timeIntervalSince1970 : (startEpoch + 1800);
      var urlStr = '';
      try { if (ev.URL) urlStr = ObjC.unwrap(ev.URL.absoluteString) || ''; } catch (e) {}
      var locStr = '';
      try { locStr = ObjC.unwrap(ev.location) || ''; } catch (e) {}
      var notesStr = '';
      try { notesStr = ObjC.unwrap(ev.notes) || ''; } catch (e) {}
      out.push({
        title: title,
        startEpoch: startEpoch,
        endEpoch: endEpoch,
        url: urlStr,
        location: locStr,
        notes: notesStr
      });
    }
  }
  return JSON.stringify({ ok: true, status: status, events: out });
}
";

        private readonly Object _lock = new Object();
        private readonly AgentDeckConfig _config;
        private readonly HttpClient _dygmaHttp;
        private readonly HttpClient _icsHttp;

        private CancellationTokenSource _cts;
        private Task _fastLoopTask;
        private Task _calendarLoopTask;
        private Task _pulseLoopTask;

        private DeskStatusSnapshot _snapshot = new DeskStatusSnapshot();
        private volatile CalendarMeetingEvent[] _calendarEvents;
        private Int32 _lastNonZeroMicVolume = 80;
        private Boolean _trackedFocusOn = false;
        private Boolean _disposed = false;

        public event Action StateChanged;

        public DeskStatusMonitor(AgentDeckConfig config)
        {
            this._config = config ?? new AgentDeckConfig();
            this._dygmaHttp = new HttpClient { Timeout = TimeSpan.FromMilliseconds(300) };
            this._icsHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        }

        public DeskStatusSnapshot Snapshot
        {
            get
            {
                lock (this._lock)
                {
                    return this._snapshot;
                }
            }
        }

        public void Start()
        {
            if (this._cts != null)
                return;

            this._cts = new CancellationTokenSource();
            var ct = this._cts.Token;

            this._fastLoopTask = Task.Run(() => this.RunFastLoopAsync(ct), ct);
            this._calendarLoopTask = Task.Run(() => this.RunCalendarLoopAsync(ct), ct);
            this._pulseLoopTask = Task.Run(() => this.RunPulseLoopAsync(ct), ct);
        }

        public void Stop()
        {
            var cts = this._cts;
            this._cts = null;
            if (cts != null)
            {
                try { cts.Cancel(); } catch { /* ignore */ }
                try { cts.Dispose(); } catch { /* ignore */ }
            }
        }

        public void Dispose()
        {
            if (this._disposed) return;
            this._disposed = true;
            this.Stop();
            this._dygmaHttp.Dispose();
            this._icsHttp.Dispose();
        }

        public void TriggerCalendarRefresh()
        {
            var cts = this._cts;
            if (cts == null || cts.IsCancellationRequested)
                return;

            Task.Run(async () =>
            {
                try
                {
                    await this.PollCalendarOnceAsync(cts.Token).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    PluginLog.Warning(ex, "DeskStatusMonitor manual calendar refresh failed.");
                }
            });
        }

        public void ToggleMicMute()
        {
            Task.Run(async () =>
            {
                try
                {
                    var currentVol = MacAutomation.GetMicInputVolume();
                    Boolean targetMuted;
                    Int32 targetVol;

                    lock (this._lock)
                    {
                        var currentlyMuted = currentVol.HasValue ? currentVol.Value == 0 : this._snapshot.IsMicMuted;
                        if (currentVol.HasValue && currentVol.Value > 0)
                            this._lastNonZeroMicVolume = currentVol.Value;

                        targetMuted = !currentlyMuted;
                        targetVol = targetMuted ? 0 : Math.Clamp(this._lastNonZeroMicVolume, 15, 100);
                    }

                    MacAutomation.SetMicInputVolume(targetVol);

                    this.UpdateSnapshot(s => new DeskStatusSnapshot
                    {
                        InCall = s.InCall,
                        IsMicMuted = targetMuted,
                        MicInputVolume = targetVol,
                        DygmaConnected = s.DygmaConnected,
                        CurrentMeeting = s.CurrentMeeting,
                        NextMeeting = s.NextMeeting,
                        DaylineState = s.DaylineState,
                        DaylineMinutes = s.DaylineMinutes,
                        FocusOn = s.FocusOn,
                        PulsePhase = s.PulsePhase,
                    });

                    await this.NotifyDygmaCallMutedAsync(targetMuted).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    PluginLog.Warning(ex, "ToggleMicMute failed.");
                }
            });
        }

        public void JoinMeetingAndRecord(CalendarMeetingEvent ev)
        {
            Task.Run(() =>
            {
                try
                {
                    // Never open the meeting or start transcription outside the allowed window.
                    if (!this.IsMeetingJoinable(ev, DateTimeOffset.UtcNow))
                        return;

                    if (ev != null && !String.IsNullOrWhiteSpace(ev.MeetingUrl))
                    {
                        MacAutomation.OpenUrl(ev.MeetingUrl);
                    }

                    if (this._config.StartNotionRecorder)
                    {
                        MacAutomation.StartNotionMeetRecorder();
                    }
                }
                catch (Exception ex)
                {
                    PluginLog.Warning(ex, "JoinMeetingAndRecord failed.");
                }
            });
        }

        public void ToggleFocusDnd()
        {
            Task.Run(() =>
            {
                try
                {
                    var shortcutName = String.IsNullOrWhiteSpace(this._config.FocusShortcutName)
                        ? "Toggle Focus"
                        : this._config.FocusShortcutName;

                    var (ok, _) = MacAutomation.RunShortcut(shortcutName);

                    Boolean newFocusOn;
                    lock (this._lock)
                    {
                        this._trackedFocusOn = !this._trackedFocusOn;
                        newFocusOn = this._trackedFocusOn;
                    }

                    if (ok && newFocusOn && this._config.PauseMediaOnFocus)
                    {
                        MacAutomation.PauseActiveMedia();
                    }

                    Thread.Sleep(250);
                    var detected = this.TryReadMacOsFocusState();
                    if (detected.HasValue)
                    {
                        lock (this._lock)
                        {
                            this._trackedFocusOn = detected.Value;
                            newFocusOn = detected.Value;
                        }
                    }

                    this.UpdateSnapshot(s => new DeskStatusSnapshot
                    {
                        InCall = s.InCall,
                        IsMicMuted = s.IsMicMuted,
                        MicInputVolume = s.MicInputVolume,
                        DygmaConnected = s.DygmaConnected,
                        CurrentMeeting = s.CurrentMeeting,
                        NextMeeting = s.NextMeeting,
                        DaylineState = s.DaylineState,
                        DaylineMinutes = s.DaylineMinutes,
                        FocusOn = newFocusOn,
                        PulsePhase = s.PulsePhase,
                    });
                }
                catch (Exception ex)
                {
                    PluginLog.Warning(ex, "ToggleFocusDnd failed.");
                }
            });
        }

        private Boolean IsMeetingJoinable(CalendarMeetingEvent ev, DateTimeOffset nowUtc)
        {
            if (ev == null)
                return false;

            var graceMinutes = this._config.MeetingGraceMinutes;
            if (graceMinutes < 0 || graceMinutes > 60)
                graceMinutes = 5;

            // Inclusive window: [start, start + meetingGraceMinutes]. Never before start.
            var sinceStart = nowUtc - ev.StartUtc;
            if (sinceStart < TimeSpan.Zero || sinceStart > TimeSpan.FromMinutes(graceMinutes))
                return false;

            return ev.EndUtc <= ev.StartUtc || nowUtc < ev.EndUtc;
        }

        public CalendarMeetingEvent GetStartingSoonMeeting(DeskStatusSnapshot snap, DateTimeOffset nowUtc)
        {
            // Use the full calendar so overlapping meetings do not hide a newly started one.
            var events = this._calendarEvents ?? new[] { snap.CurrentMeeting, snap.NextMeeting };
            CalendarMeetingEvent selected = null;
            foreach (var ev in events)
            {
                if (this.IsMeetingJoinable(ev, nowUtc) &&
                    (selected == null || ev.StartUtc > selected.StartUtc))
                    selected = ev;
            }
            return selected;
        }

        private async Task RunFastLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await this.PollFastOnceAsync(ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    PluginLog.Warning(ex, "DeskStatusMonitor fast poll error.");
                }

                try
                {
                    await Task.Delay(2500, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private async Task RunCalendarLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await this.PollCalendarOnceAsync(ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    PluginLog.Warning(ex, "DeskStatusMonitor calendar poll error.");
                }

                try
                {
                    await Task.Delay(30000, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private async Task RunPulseLoopAsync(CancellationToken ct)
        {
            CalendarMeetingEvent previousJoinable = null;
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(1500, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                var snap = this.Snapshot;
                var nowUtc = DateTimeOffset.UtcNow;
                var joinable = this.GetStartingSoonMeeting(snap, nowUtc);
                var needsPulse =
                    (!snap.InCall && joinable != null) ||
                    snap.DaylineState == DaylineTileState.BreakDue;

                var joinWindowEnded = previousJoinable != null && joinable == null;
                previousJoinable = joinable;
                if (joinWindowEnded && !needsPulse)
                    this.StateChanged?.Invoke();

                if (needsPulse)
                {
                    this.UpdateSnapshot(s => new DeskStatusSnapshot
                    {
                        InCall = s.InCall,
                        IsMicMuted = s.IsMicMuted,
                        MicInputVolume = s.MicInputVolume,
                        DygmaConnected = s.DygmaConnected,
                        CurrentMeeting = s.CurrentMeeting,
                        NextMeeting = s.NextMeeting,
                        DaylineState = s.DaylineState,
                        DaylineMinutes = s.DaylineMinutes,
                        FocusOn = s.FocusOn,
                        PulsePhase = !s.PulsePhase,
                    });
                }
            }
        }

        private async Task PollFastOnceAsync(CancellationToken ct)
        {
            var (dygmaUp, dygmaCallMuted) = await this.QueryDygmaStatusAsync(ct).ConfigureAwait(false);
            var (daylineState, daylineMinutes, daylineActiveCall) = this.ReadDaylineState();

            var micVol = MacAutomation.GetMicInputVolume();
            Int32 effectiveVol;
            Boolean isMuted;
            lock (this._lock)
            {
                if (micVol.HasValue && micVol.Value > 0)
                    this._lastNonZeroMicVolume = micVol.Value;

                effectiveVol = micVol ?? this._snapshot.MicInputVolume;
                isMuted = micVol.HasValue ? micVol.Value == 0 : this._snapshot.IsMicMuted;
            }

            var inCall = dygmaCallMuted || daylineActiveCall;
            if (!inCall && OperatingSystem.IsMacOS())
            {
                var zoomInCall = this.IsZoomCallActive();
                if (zoomInCall)
                {
                    inCall = true;
                    if (!isMuted && this.IsZoomMenuMuted())
                        isMuted = true;
                }
                else if (this.HasPmsetCallAssertion())
                {
                    inCall = true;
                }
            }

            if (dygmaCallMuted)
            {
                inCall = true;
                isMuted = true;
            }

            var detectedFocus = this.TryReadMacOsFocusState();
            Boolean focusOn;
            lock (this._lock)
            {
                if (detectedFocus.HasValue)
                    this._trackedFocusOn = detectedFocus.Value;
                focusOn = this._trackedFocusOn;
            }

            this.UpdateSnapshot(s => new DeskStatusSnapshot
            {
                InCall = inCall,
                IsMicMuted = isMuted,
                MicInputVolume = effectiveVol,
                DygmaConnected = dygmaUp,
                CurrentMeeting = s.CurrentMeeting,
                NextMeeting = s.NextMeeting,
                DaylineState = daylineState,
                DaylineMinutes = daylineMinutes,
                FocusOn = focusOn,
                PulsePhase = s.PulsePhase,
            });
        }

        private async Task<(Boolean Connected, Boolean CallMuted)> QueryDygmaStatusAsync(CancellationToken ct)
        {
            var baseUrl = this._config.DygmaGlowUrl?.TrimEnd('/');
            if (String.IsNullOrWhiteSpace(baseUrl))
                return (false, false);

            try
            {
                using var resp = await this._dygmaHttp.GetAsync($"{baseUrl}/api/status", ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                    return (false, false);

                var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                var callMuted = false;
                if (root.TryGetProperty("signals", out var signals) &&
                    signals.ValueKind == JsonValueKind.Object &&
                    signals.TryGetProperty("call_muted", out var cm) &&
                    cm.ValueKind == JsonValueKind.Object &&
                    cm.TryGetProperty("active", out var activeEl) &&
                    activeEl.ValueKind == JsonValueKind.True)
                {
                    callMuted = true;
                }

                return (true, callMuted);
            }
            catch
            {
                return (false, false);
            }
        }

        private async Task NotifyDygmaCallMutedAsync(Boolean muted)
        {
            var baseUrl = this._config.DygmaGlowUrl?.TrimEnd('/');
            if (String.IsNullOrWhiteSpace(baseUrl))
                return;

            try
            {
                var payload = JsonSerializer.Serialize(new
                {
                    source = "call_muted",
                    active = muted,
                    detail = "MX Agent Deck"
                });
                using var content = new StringContent(payload, Encoding.UTF8, "application/json");
                using var resp = await this._dygmaHttp.PostAsync($"{baseUrl}/api/signal", content).ConfigureAwait(false);
            }
            catch
            {
                // Best-effort sync; ignore if dygma-agent-glow isn't running
            }
        }

        private Boolean IsZoomCallActive()
        {
            var (ok, _, _) = MacAutomation.RunProcessCapture("/usr/bin/pgrep", new[] { "-x", "CptHost" }, 1000);
            return ok;
        }

        private Boolean IsZoomMenuMuted()
        {
            var (ok, stdout, _) = MacAutomation.RunProcessCapture(
                "/usr/bin/osascript",
                new[]
                {
                    "-e",
                    "tell application \"System Events\" to tell process \"zoom.us\" to exists menu item \"Unmute Audio\" of menu \"Meeting\" of menu bar 1"
                },
                1500);
            return ok && stdout.Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        private Boolean HasPmsetCallAssertion()
        {
            var (ok, stdout, _) = MacAutomation.RunProcessCapture("/usr/bin/pmset", new[] { "-g", "assertions" }, 1500);
            if (!ok || String.IsNullOrEmpty(stdout))
                return false;

            using var reader = new StringReader(stdout);
            String line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Contains("pid ", StringComparison.Ordinal) && PmsetCallRegex.IsMatch(line))
                    return true;
            }
            return false;
        }

        private (DaylineTileState State, Int32 Minutes, Boolean ActiveCall) ReadDaylineState()
        {
            try
            {
                var path = ExpandPath(this._config.DaylineStatePath);
                if (String.IsNullOrWhiteSpace(path) || !File.Exists(path))
                    return (DaylineTileState.NotFound, 0, false);

                var info = new FileInfo(path);
                var nowUtc = DateTimeOffset.UtcNow;
                var isFreshForCall = (nowUtc - info.LastWriteTimeUtc) <= TimeSpan.FromMinutes(5);

                var json = File.ReadAllText(path);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    return (DaylineTileState.Idle, 0, false);

                var activeTalk = root.TryGetProperty("activeTalkSession", out var talkEl) &&
                                 talkEl.ValueKind != JsonValueKind.Null &&
                                 talkEl.ValueKind != JsonValueKind.Undefined;

                if (root.TryGetProperty("liveSession", out var liveEl) &&
                    liveEl.ValueKind == JsonValueKind.Object)
                {
                    var rem = ExtractLiveSessionRemainingMinutes(liveEl, nowUtc);
                    return (DaylineTileState.OnBreak, rem, activeTalk && isFreshForCall);
                }

                JsonElement daysEl;
                if (!root.TryGetProperty("days", out daysEl) || daysEl.ValueKind != JsonValueKind.Array)
                {
                    if (!root.TryGetProperty("workDays", out daysEl) || daysEl.ValueKind != JsonValueKind.Array)
                        return (DaylineTileState.Idle, 0, activeTalk && isFreshForCall);
                }

                var todayKey = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                JsonElement? today = null;
                foreach (var d in daysEl.EnumerateArray())
                {
                    if (d.ValueKind == JsonValueKind.Object &&
                        d.TryGetProperty("dayKey", out var dk) &&
                        dk.ValueKind == JsonValueKind.String &&
                        String.Equals(dk.GetString(), todayKey, StringComparison.Ordinal))
                    {
                        today = d;
                        break;
                    }
                }

                if (!today.HasValue)
                    return (DaylineTileState.Idle, 0, activeTalk && isFreshForCall);

                var day = today.Value;
                if (day.TryGetProperty("isOff", out var offEl) && offEl.ValueKind == JsonValueKind.True)
                    return (DaylineTileState.Idle, 0, activeTalk && isFreshForCall);

                var dayEnd = TryGetIsoDate(day, "end");
                if (dayEnd.HasValue && dayEnd.Value <= nowUtc)
                    return (DaylineTileState.Idle, 0, activeTalk && isFreshForCall);

                var focusUntil = TryGetIsoDate(day, "focusUntil");
                if (focusUntil.HasValue && focusUntil.Value > nowUtc)
                {
                    var mins = Math.Max(1, (Int32)Math.Ceiling((focusUntil.Value - nowUtc).TotalMinutes));
                    return (DaylineTileState.Focus, mins, activeTalk && isFreshForCall);
                }

                var due = TryGetIsoDate(day, "snoozedUntil") ?? TryGetIsoDate(day, "nextBreakDue");
                if (due.HasValue)
                {
                    var delta = due.Value - nowUtc;
                    if (delta <= TimeSpan.FromSeconds(30))
                    {
                        if (activeTalk && isFreshForCall)
                            return (DaylineTileState.Idle, 0, true);
                        return (DaylineTileState.BreakDue, 0, false);
                    }

                    var mins = Math.Max(1, (Int32)Math.Ceiling(delta.TotalMinutes));
                    return (DaylineTileState.UpcomingBreak, mins, activeTalk && isFreshForCall);
                }

                return (DaylineTileState.Idle, 0, activeTalk && isFreshForCall);
            }
            catch
            {
                return (DaylineTileState.Idle, 0, false);
            }
        }

        private static Int32 ExtractLiveSessionRemainingMinutes(JsonElement liveEl, DateTimeOffset nowUtc)
        {
            var end = TryGetIsoDate(liveEl, "endsAt")
                   ?? TryGetIsoDate(liveEl, "end")
                   ?? TryGetIsoDate(liveEl, "targetEnd")
                   ?? TryGetIsoDate(liveEl, "endDate");

            if (end.HasValue)
            {
                return Math.Max(0, (Int32)Math.Ceiling((end.Value - nowUtc).TotalMinutes));
            }

            var started = TryGetIsoDate(liveEl, "startedAt") ?? TryGetIsoDate(liveEl, "start");
            if (started.HasValue &&
                liveEl.TryGetProperty("durationSeconds", out var durEl) &&
                durEl.ValueKind == JsonValueKind.Number &&
                durEl.TryGetDouble(out var durSec))
            {
                var target = started.Value.AddSeconds(durSec);
                return Math.Max(0, (Int32)Math.Ceiling((target - nowUtc).TotalMinutes));
            }

            return 0;
        }

        private static DateTimeOffset? TryGetIsoDate(JsonElement obj, String prop)
        {
            if (obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String)
            {
                var s = el.GetString();
                if (!String.IsNullOrWhiteSpace(s) &&
                    DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var dto))
                {
                    return dto;
                }
            }
            return null;
        }

        private Boolean? TryReadMacOsFocusState()
        {
            if (!OperatingSystem.IsMacOS())
                return null;

            try
            {
                var path = ExpandPath("~/Library/DoNotDisturb/DB/Assertions.json");
                if (!File.Exists(path))
                    return null;

                var json = File.ReadAllText(path);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("data", out var dataEl) &&
                    dataEl.ValueKind == JsonValueKind.Array &&
                    dataEl.GetArrayLength() > 0)
                {
                    var first = dataEl[0];
                    if (first.ValueKind == JsonValueKind.Object &&
                        first.TryGetProperty("storeAssertionRecords", out var records) &&
                        records.ValueKind == JsonValueKind.Array)
                    {
                        return records.GetArrayLength() > 0;
                    }
                }
                return false;
            }
            catch
            {
                return null;
            }
        }

        private async Task PollCalendarOnceAsync(CancellationToken ct)
        {
            List<CalendarMeetingEvent> events = null;

            if (OperatingSystem.IsMacOS())
            {
                events = this.TryQueryEventKitEvents();
            }

            if (events == null && !String.IsNullOrWhiteSpace(this._config.CalendarIcsUrl))
            {
                events = await this.TryFetchIcsEventsAsync(this._config.CalendarIcsUrl, ct).ConfigureAwait(false);
            }

            if (events == null)
                return;

            var nowUtc = DateTimeOffset.UtcNow;
            CalendarMeetingEvent current = null;
            CalendarMeetingEvent next = null;

            events.Sort((a, b) => a.StartUtc.CompareTo(b.StartUtc));
            foreach (var ev in events)
            {
                if (ev.StartUtc <= nowUtc && ev.EndUtc > nowUtc)
                {
                    if (current == null || ev.EndUtc < current.EndUtc)
                        current = ev;
                }
                else if (ev.StartUtc > nowUtc)
                {
                    if (next == null)
                        next = ev;
                }
            }

            this._calendarEvents = events.ToArray();
            this.UpdateSnapshot(s => new DeskStatusSnapshot
            {
                InCall = s.InCall,
                IsMicMuted = s.IsMicMuted,
                MicInputVolume = s.MicInputVolume,
                DygmaConnected = s.DygmaConnected,
                CurrentMeeting = current,
                NextMeeting = next,
                DaylineState = s.DaylineState,
                DaylineMinutes = s.DaylineMinutes,
                FocusOn = s.FocusOn,
                PulsePhase = s.PulsePhase,
            });
        }

        private List<CalendarMeetingEvent> TryQueryEventKitEvents()
        {
            try
            {
                var (ok, stdout, _) = MacAutomation.RunProcessCapture(
                    "/usr/bin/osascript",
                    new[] { "-l", "JavaScript", "-e", EventKitJxaScript },
                    5000);

                if (!ok || String.IsNullOrWhiteSpace(stdout))
                    return null;

                using var doc = JsonDocument.Parse(stdout.Trim());
                var root = doc.RootElement;
                if (!root.TryGetProperty("ok", out var okEl) || okEl.ValueKind != JsonValueKind.True)
                    return null;

                var list = new List<CalendarMeetingEvent>();
                if (root.TryGetProperty("events", out var evs) && evs.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in evs.EnumerateArray())
                    {
                        if (!el.TryGetProperty("startEpoch", out var se) || se.ValueKind != JsonValueKind.Number)
                            continue;

                        var start = DateTimeOffset.FromUnixTimeSeconds((Int64)se.GetDouble());
                        var end = el.TryGetProperty("endEpoch", out var ee) && ee.ValueKind == JsonValueKind.Number
                            ? DateTimeOffset.FromUnixTimeSeconds((Int64)ee.GetDouble())
                            : start.AddMinutes(30);

                        var title = el.TryGetProperty("title", out var te) && te.ValueKind == JsonValueKind.String
                            ? te.GetString()
                            : "Meeting";
                        var url = el.TryGetProperty("url", out var ue) && ue.ValueKind == JsonValueKind.String
                            ? ue.GetString()
                            : "";
                        var loc = el.TryGetProperty("location", out var le) && le.ValueKind == JsonValueKind.String
                            ? le.GetString()
                            : "";
                        var notes = el.TryGetProperty("notes", out var ne) && ne.ValueKind == JsonValueKind.String
                            ? ne.GetString()
                            : "";

                        list.Add(new CalendarMeetingEvent
                        {
                            Title = String.IsNullOrWhiteSpace(title) ? "Meeting" : title.Trim(),
                            StartUtc = start,
                            EndUtc = end,
                            MeetingUrl = ExtractMeetingUrl(url, loc, notes),
                        });
                    }
                }
                return list;
            }
            catch
            {
                return null;
            }
        }

        private async Task<List<CalendarMeetingEvent>> TryFetchIcsEventsAsync(String icsUrl, CancellationToken ct)
        {
            try
            {
                using var resp = await this._icsHttp.GetAsync(icsUrl.Trim(), ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                    return null;

                var raw = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                return ParseIcsEvents(raw, DateTimeOffset.UtcNow);
            }
            catch
            {
                return null;
            }
        }

        private static List<CalendarMeetingEvent> ParseIcsEvents(String icsText, DateTimeOffset nowUtc)
        {
            var result = new List<CalendarMeetingEvent>();
            if (String.IsNullOrWhiteSpace(icsText))
                return result;

            var unfolded = icsText.Replace("\r\n ", "").Replace("\r\n\t", "")
                                  .Replace("\n ", "").Replace("\n\t", "");
            var lines = unfolded.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);

            var windowStart = nowUtc.AddHours(-1);
            var windowEnd = nowUtc.AddHours(12);

            Boolean inEvent = false;
            String summary = null;
            String location = null;
            String description = null;
            String url = null;
            DateTimeOffset? dtStart = null;
            DateTimeOffset? dtEnd = null;
            Boolean allDay = false;

            foreach (var rawLine in lines)
            {
                var line = rawLine.Trim();
                if (line.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase))
                {
                    inEvent = true;
                    summary = location = description = url = null;
                    dtStart = dtEnd = null;
                    allDay = false;
                    continue;
                }

                if (line.Equals("END:VEVENT", StringComparison.OrdinalIgnoreCase))
                {
                    if (inEvent && !allDay && dtStart.HasValue)
                    {
                        var end = dtEnd ?? dtStart.Value.AddMinutes(30);
                        if (end >= windowStart && dtStart.Value <= windowEnd)
                        {
                            result.Add(new CalendarMeetingEvent
                            {
                                Title = String.IsNullOrWhiteSpace(summary) ? "Meeting" : UnescapeIcs(summary),
                                StartUtc = dtStart.Value,
                                EndUtc = end,
                                MeetingUrl = ExtractMeetingUrl(url, UnescapeIcs(location), UnescapeIcs(description)),
                            });
                        }
                    }
                    inEvent = false;
                    continue;
                }

                if (!inEvent)
                    continue;

                var colon = line.IndexOf(':');
                if (colon <= 0)
                    continue;

                var keyPart = line.Substring(0, colon);
                var valPart = line.Substring(colon + 1);
                var semi = keyPart.IndexOf(';');
                var key = (semi >= 0 ? keyPart.Substring(0, semi) : keyPart).ToUpperInvariant();

                switch (key)
                {
                    case "SUMMARY":
                        summary = valPart;
                        break;
                    case "LOCATION":
                        location = valPart;
                        break;
                    case "DESCRIPTION":
                        description = valPart;
                        break;
                    case "URL":
                        url = valPart;
                        break;
                    case "DTSTART":
                        if (keyPart.Contains("VALUE=DATE", StringComparison.OrdinalIgnoreCase) && !valPart.Contains('T'))
                            allDay = true;
                        else
                            dtStart = ParseIcsTimestamp(valPart);
                        break;
                    case "DTEND":
                        dtEnd = ParseIcsTimestamp(valPart);
                        break;
                }
            }

            return result;
        }

        private static DateTimeOffset? ParseIcsTimestamp(String value)
        {
            if (String.IsNullOrWhiteSpace(value))
                return null;

            var v = value.Trim();
            if (v.EndsWith("Z", StringComparison.OrdinalIgnoreCase) &&
                DateTime.TryParseExact(v, "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utcDt))
            {
                return new DateTimeOffset(utcDt, TimeSpan.Zero);
            }

            if (DateTime.TryParseExact(v, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var localDt))
            {
                return new DateTimeOffset(localDt).ToUniversalTime();
            }

            return null;
        }

        private static String UnescapeIcs(String s)
        {
            if (String.IsNullOrEmpty(s)) return String.Empty;
            return s.Replace("\\n", " ").Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\");
        }

        private static String ExtractMeetingUrl(String url, String location, String notes)
        {
            foreach (var candidate in new[] { url, location, notes })
            {
                if (String.IsNullOrWhiteSpace(candidate))
                    continue;

                var m = MeetingUrlRegex.Match(candidate);
                if (m.Success)
                    return m.Value.TrimEnd('.', ',', ';', ')', ']', '>');
            }

            if (!String.IsNullOrWhiteSpace(url) &&
                Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) &&
                (uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ||
                 uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase)))
            {
                return url.Trim();
            }

            return String.Empty;
        }

        private static String ExpandPath(String path)
        {
            if (String.IsNullOrWhiteSpace(path))
                return path;

            if (path.StartsWith("~/", StringComparison.Ordinal))
            {
                var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                return Path.Combine(home, path.Substring(2));
            }

            return path;
        }

        private void UpdateSnapshot(Func<DeskStatusSnapshot, DeskStatusSnapshot> updater)
        {
            Boolean changed;
            lock (this._lock)
            {
                var prev = this._snapshot;
                var next = updater(prev);
                changed = !SnapshotsEqual(prev, next);
                this._snapshot = next;
            }

            if (changed)
                this.StateChanged?.Invoke();
        }

        private static Boolean SnapshotsEqual(DeskStatusSnapshot a, DeskStatusSnapshot b)
        {
            return a.InCall == b.InCall &&
                   a.IsMicMuted == b.IsMicMuted &&
                   a.MicInputVolume == b.MicInputVolume &&
                   a.DygmaConnected == b.DygmaConnected &&
                   a.DaylineState == b.DaylineState &&
                   a.DaylineMinutes == b.DaylineMinutes &&
                   a.FocusOn == b.FocusOn &&
                   a.PulsePhase == b.PulsePhase &&
                   EventsEqual(a.CurrentMeeting, b.CurrentMeeting) &&
                   EventsEqual(a.NextMeeting, b.NextMeeting);
        }

        private static Boolean EventsEqual(CalendarMeetingEvent a, CalendarMeetingEvent b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null) return false;
            return a.Title == b.Title &&
                   a.StartUtc == b.StartUtc &&
                   a.EndUtc == b.EndUtc &&
                   a.MeetingUrl == b.MeetingUrl;
        }
    }
}
