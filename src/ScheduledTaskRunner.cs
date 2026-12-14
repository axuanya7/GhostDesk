using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Threading;
using Microsoft.Win32;

namespace GhostDesk
{
    internal sealed class ScheduledTaskRunner : IDisposable
    {
        private static readonly TimeSpan MinWakeDelay = TimeSpan.FromMilliseconds(250);
        private static readonly TimeSpan MaxWakeDelay = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan ImmediateWakeDelay = TimeSpan.FromMilliseconds(500);
        private static readonly TimeSpan TriggerGrace = TimeSpan.FromMinutes(2);

        private readonly AppConfig _config;
        private readonly Func<ScheduledTaskConfig, bool> _runTask;
        private readonly Dictionary<string, PendingTask> _pendingTasks;
        private Dispatcher _dispatcher;
        private DispatcherTimer _timer;
        private bool _checking;
        private bool _systemEventsHooked;

        public event Action TasksChanged;

        private sealed class PendingTask
        {
            public ScheduledTaskConfig Task;
            public DateTime OccurrenceUtc;
            public ScheduledTaskCountdownWindow Window;
        }

        public ScheduledTaskRunner(
            AppConfig config,
            Func<ScheduledTaskConfig, bool> runTask)
        {
            _config = config;
            _runTask = runTask;
            _pendingTasks = new Dictionary<string, PendingTask>(
                StringComparer.Ordinal);
        }

        public void Start()
        {
            if (_timer != null)
            {
                return;
            }

            _dispatcher = Dispatcher.CurrentDispatcher;
            _timer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher);
            _timer.Interval = MaxWakeDelay;
            _timer.Tick += Timer_Tick;
            HookSystemEvents();
            CheckTasks();
        }

        private void HookSystemEvents()
        {
            if (_systemEventsHooked)
            {
                return;
            }

            try
            {
                SystemEvents.TimeChanged += SystemEvents_TimeChanged;
                SystemEvents.PowerModeChanged += SystemEvents_PowerModeChanged;
                _systemEventsHooked = true;
            }
            catch
            {
            }
        }

        private void UnhookSystemEvents()
        {
            if (!_systemEventsHooked)
            {
                return;
            }

            _systemEventsHooked = false;
            try
            {
                SystemEvents.TimeChanged -= SystemEvents_TimeChanged;
            }
            catch
            {
            }

            try
            {
                SystemEvents.PowerModeChanged -= SystemEvents_PowerModeChanged;
            }
            catch
            {
            }
        }

        private void SystemEvents_TimeChanged(object sender, EventArgs e)
        {
            DispatchCheckNow();
        }

        private void SystemEvents_PowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e != null && e.Mode == PowerModes.Resume)
            {
                DispatchCheckNow();
            }
        }

        private void DispatchCheckNow()
        {
            Dispatcher dispatcher = _dispatcher;
            if (dispatcher == null || dispatcher.HasShutdownStarted)
            {
                return;
            }

            dispatcher.BeginInvoke(
                DispatcherPriority.Background,
                new Action(CheckNow));
        }

        public void CheckNow()
        {
            CheckTasks();
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            CheckTasks();
        }

        private void RescheduleTimer()
        {
            if (_timer == null)
            {
                return;
            }

            TimeSpan? nextDelay = ComputeNextWakeDelay(_config, DateTime.Now, TriggerGrace);
            if (!nextDelay.HasValue)
            {
                _timer.Stop();
                return;
            }

            _timer.Stop();
            _timer.Interval = nextDelay.Value;
            _timer.Start();
        }

        private void CheckTasks()
        {
            if (_checking)
            {
                return;
            }

            _checking = true;
            try
            {
                DateTime now = DateTime.Now;
                PrunePendingTasks();

                if (_config.ScheduledTasks == null ||
                    _config.ScheduledTasks.Count == 0)
                {
                    return;
                }

                for (int index = 0; index < _config.ScheduledTasks.Count; index++)
                {
                    ScheduledTaskConfig task = _config.ScheduledTasks[index];
                    if (task == null)
                    {
                        continue;
                    }

                    DateTime occurrenceUtc = GetDueOccurrence(
                        task,
                        now,
                        TriggerGrace);
                    if (occurrenceUtc == DateTime.MinValue)
                    {
                        continue;
                    }

                    string taskId = task.Id ?? "";
                    PendingTask pending;
                    if (_pendingTasks.TryGetValue(taskId, out pending))
                    {
                        if (pending.OccurrenceUtc == occurrenceUtc &&
                            object.ReferenceEquals(pending.Task, task))
                        {
                            continue;
                        }

                        ClosePending(pending);
                        _pendingTasks.Remove(taskId);
                    }

                    int countdownSeconds = GetEffectiveCountdownSeconds(task);
                    if (countdownSeconds <= 0)
                    {
                        ExecuteOccurrence(task, occurrenceUtc);
                        continue;
                    }

                    PendingTask created = new PendingTask();
                    created.Task = task;
                    created.OccurrenceUtc = occurrenceUtc;
                    PendingTask captured = created;
                    created.Window = new ScheduledTaskCountdownWindow(
                        task,
                        occurrenceUtc.ToLocalTime(),
                        delegate
                        {
                            ExecutePending(captured);
                        },
                        delegate
                        {
                            CancelPending(captured);
                        });
                    _pendingTasks[taskId] = created;
                    created.Window.Show();
                }
            }
            finally
            {
                _checking = false;
                RescheduleTimer();
            }
        }

        private void PrunePendingTasks()
        {
            if (_pendingTasks.Count == 0)
            {
                return;
            }

            List<string> remove = new List<string>();
            foreach (KeyValuePair<string, PendingTask> pair in _pendingTasks)
            {
                PendingTask pending = pair.Value;
                ScheduledTaskConfig current = FindTaskById(pair.Key);
                if (!object.ReferenceEquals(pending.Task, current) ||
                    current == null ||
                    !current.Enabled)
                {
                    remove.Add(pair.Key);
                }
            }

            for (int index = 0; index < remove.Count; index++)
            {
                PendingTask pending;
                if (_pendingTasks.TryGetValue(remove[index], out pending))
                {
                    ClosePending(pending);
                    _pendingTasks.Remove(remove[index]);
                }
            }
        }

        private ScheduledTaskConfig FindTaskById(string taskId)
        {
            if (_config.ScheduledTasks == null)
            {
                return null;
            }

            for (int index = 0; index < _config.ScheduledTasks.Count; index++)
            {
                ScheduledTaskConfig task = _config.ScheduledTasks[index];
                if (task != null &&
                    string.Equals(task.Id ?? "", taskId ?? "", StringComparison.Ordinal))
                {
                    return task;
                }
            }

            return null;
        }

        private void ExecutePending(PendingTask pending)
        {
            if (pending == null)
            {
                return;
            }

            string taskId = pending.Task == null ? "" : (pending.Task.Id ?? "");
            PendingTask current;
            if (!_pendingTasks.TryGetValue(taskId, out current) ||
                !object.ReferenceEquals(current, pending))
            {
                return;
            }

            _pendingTasks.Remove(taskId);
            pending.Window = null;
            ExecuteOccurrence(pending.Task, pending.OccurrenceUtc);
            RescheduleTimer();
        }

        private void CancelPending(PendingTask pending)
        {
            if (pending == null)
            {
                return;
            }

            string taskId = pending.Task == null ? "" : (pending.Task.Id ?? "");
            PendingTask current;
            if (!_pendingTasks.TryGetValue(taskId, out current) ||
                !object.ReferenceEquals(current, pending))
            {
                return;
            }

            _pendingTasks.Remove(taskId);
            pending.Window = null;
            RecordAttempt(pending.Task, pending.OccurrenceUtc);
            RescheduleTimer();
        }

        private void ExecuteOccurrence(
            ScheduledTaskConfig task,
            DateTime occurrenceUtc)
        {
            bool accepted = false;
            try
            {
                accepted = _runTask == null || _runTask(task);
            }
            catch
            {
                accepted = false;
            }

            RecordAttempt(task, occurrenceUtc);
        }

        private void RecordAttempt(
            ScheduledTaskConfig task,
            DateTime occurrenceUtc)
        {
            if (task == null)
            {
                return;
            }

            task.LastRunUtc = occurrenceUtc.ToUniversalTime().ToString(
                "o",
                CultureInfo.InvariantCulture);
            if (string.Equals(
                    task.ScheduleMode,
                    ScheduledTaskConfig.ModeOnce,
                    StringComparison.Ordinal))
            {
                task.Enabled = false;
            }

            ConfigStore.Save(_config);
            Action handler = TasksChanged;
            if (handler != null)
            {
                handler();
            }
        }

        private void ClosePending(PendingTask pending)
        {
            if (pending != null && pending.Window != null)
            {
                pending.Window.CloseSilently();
                pending.Window = null;
            }
        }

        internal static int GetEffectiveCountdownSeconds(ScheduledTaskConfig task)
        {
            if (task == null)
            {
                return 0;
            }

            int seconds = Math.Max(0, Math.Min(600, task.CountdownSeconds));
            if (string.Equals(
                    task.TaskType,
                    ScheduledTaskConfig.TypeShutdown,
                    StringComparison.Ordinal))
            {
                seconds = Math.Max(5, seconds);
            }

            return seconds;
        }

        internal static TimeSpan? ComputeNextWakeDelay(
            AppConfig config,
            DateTime nowLocal,
            TimeSpan grace)
        {
            if (config == null || config.ScheduledTasks == null || config.ScheduledTasks.Count == 0)
            {
                return null;
            }

            DateTime nowUtc = nowLocal.ToUniversalTime();
            TimeSpan earliest = TimeSpan.MaxValue;
            bool found = false;

            for (int index = 0; index < config.ScheduledTasks.Count; index++)
            {
                ScheduledTaskConfig task = config.ScheduledTasks[index];
                DateTime candidateUtc = GetNextCandidateUtc(task, nowUtc, grace);
                if (candidateUtc == DateTime.MinValue)
                {
                    continue;
                }

                if (string.Equals(task.ScheduleMode, ScheduledTaskConfig.ModeOnce, StringComparison.Ordinal) &&
                    nowUtc > candidateUtc.Add(grace))
                {
                    continue;
                }

                int countdownSeconds = GetEffectiveCountdownSeconds(task);
                DateTime reminderUtc = candidateUtc.AddSeconds(-countdownSeconds);
                TimeSpan delay = reminderUtc - nowUtc;
                if (!found || delay < earliest)
                {
                    earliest = delay;
                    found = true;
                }
            }

            if (!found)
            {
                return null;
            }

            if (earliest <= TimeSpan.Zero)
            {
                return ImmediateWakeDelay;
            }

            if (earliest.TotalSeconds < 10.0)
            {
                earliest = earliest.Add(TimeSpan.FromMilliseconds(50));
            }

            if (earliest < MinWakeDelay)
            {
                return MinWakeDelay;
            }

            if (earliest > MaxWakeDelay)
            {
                return MaxWakeDelay;
            }

            return earliest;
        }

        private static DateTime GetNextCandidateUtc(
            ScheduledTaskConfig task,
            DateTime nowUtc,
            TimeSpan grace)
        {
            if (task == null || !task.Enabled)
            {
                return DateTime.MinValue;
            }

            bool shutdown = string.Equals(
                task.TaskType,
                ScheduledTaskConfig.TypeShutdown,
                StringComparison.Ordinal);
            if (!shutdown && string.IsNullOrWhiteSpace(task.Target))
            {
                return DateTime.MinValue;
            }

            DateTime firstRunUtc = ResolveFirstRunUtc(task);
            if (firstRunUtc == DateTime.MinValue)
            {
                return DateTime.MinValue;
            }

            DateTime lastRunUtc = ParseUtc(task.LastRunUtc);
            DateTime graceStartUtc = nowUtc.Subtract(grace);
            DateTime candidateUtc;

            if (string.Equals(
                    task.ScheduleMode,
                    ScheduledTaskConfig.ModeOnce,
                    StringComparison.Ordinal))
            {
                candidateUtc = firstRunUtc;
                if (lastRunUtc >= candidateUtc)
                {
                    return DateTime.MinValue;
                }
                return candidateUtc;
            }

            if (string.Equals(
                    task.ScheduleMode,
                    ScheduledTaskConfig.ModeInterval,
                    StringComparison.Ordinal))
            {
                TimeSpan interval = TimeSpan.FromMinutes(
                    Math.Max(1, task.IntervalMinutes));
                candidateUtc = lastRunUtc >= firstRunUtc
                    ? lastRunUtc.Add(interval)
                    : firstRunUtc;

                if (candidateUtc < graceStartUtc)
                {
                    long intervalTicks = interval.Ticks;
                    long missingTicks = graceStartUtc.Ticks - candidateUtc.Ticks;
                    long steps = (missingTicks + intervalTicks - 1) / intervalTicks;
                    candidateUtc = candidateUtc.AddTicks(steps * intervalTicks);
                }

                if (lastRunUtc >= candidateUtc)
                {
                    candidateUtc = candidateUtc.Add(interval);
                }

                return candidateUtc;
            }

            TimeSpan period = string.Equals(
                task.ScheduleMode,
                ScheduledTaskConfig.ModeWeekly,
                StringComparison.Ordinal)
                ? TimeSpan.FromDays(7)
                : TimeSpan.FromDays(1);
            return GetPeriodicCandidate(
                firstRunUtc,
                lastRunUtc,
                nowUtc,
                graceStartUtc,
                period);
        }

        internal static DateTime GetDueOccurrence(
            ScheduledTaskConfig task,
            DateTime nowLocal,
            TimeSpan grace)
        {
            if (task == null || !task.Enabled)
            {
                return DateTime.MinValue;
            }

            DateTime nowUtc = nowLocal.ToUniversalTime();
            DateTime candidateUtc = GetNextCandidateUtc(task, nowUtc, grace);
            if (candidateUtc == DateTime.MinValue)
            {
                return DateTime.MinValue;
            }

            int countdownSeconds = GetEffectiveCountdownSeconds(task);
            DateTime occurrenceReminderUtc =
                candidateUtc.AddSeconds(-countdownSeconds);
            if (nowUtc < occurrenceReminderUtc || nowUtc > candidateUtc.Add(grace))
            {
                return DateTime.MinValue;
            }

            DateTime lastRunUtc = ParseUtc(task.LastRunUtc);
            if (lastRunUtc >= candidateUtc)
            {
                return DateTime.MinValue;
            }

            return candidateUtc;
        }

        private static DateTime GetPeriodicCandidate(
            DateTime firstRunUtc,
            DateTime lastRunUtc,
            DateTime nowUtc,
            DateTime graceStartUtc,
            TimeSpan period)
        {
            if (nowUtc < firstRunUtc)
            {
                return firstRunUtc;
            }

            long periodTicks = period.Ticks;
            long elapsedTicks = Math.Max(0, nowUtc.Ticks - firstRunUtc.Ticks);
            long periods = elapsedTicks / periodTicks;
            DateTime candidate = firstRunUtc.AddTicks(periods * periodTicks);

            if (candidate < graceStartUtc)
            {
                long missingTicks = graceStartUtc.Ticks - candidate.Ticks;
                long steps = (missingTicks + periodTicks - 1) / periodTicks;
                candidate = candidate.AddTicks(steps * periodTicks);
            }

            if (lastRunUtc >= firstRunUtc)
            {
                while (candidate <= lastRunUtc)
                {
                    candidate = candidate.Add(period);
                }
            }

            return candidate;
        }

        /// <summary>yyyy-MM-dd 格式的一次性日期；空或非法返回 false。</summary>
        internal static bool TryParseOnceDate(string value, out DateTime date)
        {
            date = DateTime.MinValue;
            string text = (value ?? "").Trim();
            if (text.Length == 0)
            {
                return false;
            }

            return DateTime.TryParseExact(
                text,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out date);
        }

        internal static DateTime CalculateFirstRunUtc(
            string mode,
            string time,
            int dayOfWeek,
            DateTime nowLocal)
        {
            return CalculateFirstRunUtc(mode, time, dayOfWeek, "", nowLocal);
        }

        /// <summary>
        /// 计算首次执行时间（UTC）。
        /// onceDate 为一次性任务自选的 yyyy-MM-dd；为空表示自动：
        /// 该时间今天还没过就是今天，已经过了就顺延到明天。
        /// </summary>
        internal static DateTime CalculateFirstRunUtc(
            string mode,
            string time,
            int dayOfWeek,
            string onceDate,
            DateTime nowLocal)
        {
            DateTime parsedTime;
            if (!DateTime.TryParseExact(
                    (time ?? "").Trim(),
                    "HH:mm",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out parsedTime))
            {
                parsedTime = nowLocal.Date.AddHours(9);
            }

            bool weekly = string.Equals(
                mode,
                ScheduledTaskConfig.ModeWeekly,
                StringComparison.Ordinal);
            bool once = string.Equals(
                mode,
                ScheduledTaskConfig.ModeOnce,
                StringComparison.Ordinal);

            DateTime pickedDate = DateTime.MinValue;
            bool hasPickedDate = once && TryParseOnceDate(onceDate, out pickedDate);
            DateTime baseDate = hasPickedDate ? pickedDate.Date : nowLocal.Date;

            DateTime firstRun = baseDate.Add(parsedTime.TimeOfDay);
            if (weekly)
            {
                int delta = (dayOfWeek - (int)nowLocal.DayOfWeek + 7) % 7;
                firstRun = firstRun.AddDays(delta);
            }

            if (firstRun <= nowLocal)
            {
                if (hasPickedDate)
                {
                    int guard = 0;
                    while (firstRun <= nowLocal && guard < 4000)
                    {
                        firstRun = firstRun.AddDays(1);
                        guard++;
                    }
                }
                else
                {
                    firstRun = firstRun.AddDays(weekly ? 7 : 1);
                }
            }

            return firstRun.ToUniversalTime();
        }

        private static DateTime ResolveFirstRunUtc(ScheduledTaskConfig task)
        {
            DateTime firstRunUtc = ParseUtc(task.FirstRunUtc);
            if (firstRunUtc != DateTime.MinValue)
            {
                return firstRunUtc;
            }

            DateTime createdUtc = ParseUtc(task.CreatedUtc);
            DateTime reference = createdUtc == DateTime.MinValue
                ? DateTime.Now
                : createdUtc.ToLocalTime();
            return CalculateFirstRunUtc(
                task.ScheduleMode,
                task.Time,
                task.DayOfWeek,
                task.OnceDate,
                reference);
        }

        private static DateTime ParseUtc(string value)
        {
            DateTime parsed;
            if (DateTime.TryParse(
                    value,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out parsed))
            {
                return parsed.ToUniversalTime();
            }

            return DateTime.MinValue;
        }

        public void Dispose()
        {
            UnhookSystemEvents();
            if (_timer != null)
            {
                _timer.Stop();
                _timer.Tick -= Timer_Tick;
                _timer = null;
            }

            foreach (KeyValuePair<string, PendingTask> pair in _pendingTasks)
            {
                ClosePending(pair.Value);
            }
            _pendingTasks.Clear();
            _dispatcher = null;
        }
    }
}
