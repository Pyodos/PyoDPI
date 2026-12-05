using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace DiscordDpiApp
{
    /// <summary>
    /// Contract for the per-user PyoDPI autostart entry.
    /// </summary>
    public interface IStartupManager
    {
        bool IsEnabled();
        void Enable();
        void Disable();
    }

    /// <summary>
    /// Creates, updates, inspects and removes the single per-user PyoDPI
    /// autostart entry through the Windows Task Scheduler COM API
    /// (Schedule.Service). Construction is side-effect free: the owned task is
    /// only registered when <see cref="Enable"/> is invoked explicitly.
    /// </summary>
    public sealed class StartupManager : IStartupManager
    {
        // --------------------------------------------------------------------
        // Ownership and layout constants
        // --------------------------------------------------------------------

        /// <summary>Stable marker written into the task description to prove ownership.</summary>
        internal const string OwnershipMarker = "PyoDPI managed startup task";

        /// <summary>Prefix of the per-user task name; the current user SID is appended.</summary>
        internal const string TaskNamePrefix = "PyoDPI-";

        /// <summary>Argument passed to the executable when Windows starts the task.</summary>
        internal const string StartupArgument = "--startup";

        /// <summary>20 second delay after logon, expressed as an ISO-8601 duration.</summary>
        internal const string LogonDelay = "PT20S";

        /// <summary>Zero-length execution time limit means "no time limit".</summary>
        internal const string NoTimeLimit = "PT0S";

        /// <summary>Prefix used in the description to record the owning user SID.</summary>
        internal const string OwnerSidPrefix = "OwnerSID=";

        /// <summary>On-demand launch task: lets the installed copy start elevated without a UAC prompt.</summary>
        internal const string LaunchOwnershipMarker = "PyoDPI managed launch task";
        internal const string LaunchTaskNamePrefix = "PyoDPI-Launch-";
        internal const string LaunchArgument = "--launch";

        // --------------------------------------------------------------------
        // Task Scheduler COM enumeration values (taskschd.h)
        // --------------------------------------------------------------------

        private const int TaskCreateOrUpdate = 6;          // TASK_CREATE_OR_UPDATE
        private const int TaskLogonInteractiveToken = 3;   // TASK_LOGON_INTERACTIVE_TOKEN
        private const int TaskRunLevelHighest = 1;         // TASK_RUNLEVEL_HIGHEST
        private const int TaskTriggerLogon = 9;            // TASK_TRIGGER_LOGON
        private const int TaskActionExec = 0;              // TASK_ACTION_EXEC
        private const int TaskInstancesIgnoreNew = 2;      // TASK_INSTANCES_IGNORE_NEW

        // HRESULTs that mean "the task does not exist" rather than a real fault.
        private const int HResultFileNotFound = unchecked((int)0x80070002);
        private const int HResultPathNotFound = unchecked((int)0x80070003);

        private readonly string _executablePath;
        private readonly bool _launchTask;

        /// <summary>
        /// Creates a manager for the given executable. The path is stored after
        /// being validated and normalized; nothing is written to the scheduler.
        /// </summary>
        /// <param name="executablePath">Fully qualified path to the PyoDPI executable.</param>
        public StartupManager(string executablePath) : this(executablePath, false) { }

        /// <summary>Creates a manager for the logon task, or for the on-demand launch task when <paramref name="launchTask"/> is true.</summary>
        public StartupManager(string executablePath, bool launchTask)
        {
            _launchTask = launchTask;
            if (string.IsNullOrEmpty(executablePath))
            {
                throw new ArgumentException("Executable path must not be null or empty.", "executablePath");
            }

            if (!Path.IsPathRooted(executablePath))
            {
                throw new ArgumentException("Executable path must be fully qualified (absolute).", "executablePath");
            }

            _executablePath = Path.GetFullPath(executablePath);
        }

        /// <summary>The normalized, fully qualified executable path this manager owns.</summary>
        internal string ExecutablePath
        {
            get { return _executablePath; }
        }

        private string TaskName(string sid) { return _launchTask ? LaunchTaskNamePrefix + sid : BuildTaskName(sid); }
        private string Description(string sid) { return _launchTask ? LaunchOwnershipMarker + " " + OwnerSidPrefix + sid : BuildDescription(sid); }
        private string Argument { get { return _launchTask ? LaunchArgument : StartupArgument; } }

        /// <summary>
        /// Starts the owned launch task. Returns false when it is missing, disabled,
        /// foreign or points at another executable, so the caller can fall back to UAC.
        /// </summary>
        public bool TryRun()
        {
            string sid = GetCurrentUserSid();
            dynamic service = null, folder = null, task = null, running = null;
            try
            {
                service = CreateConnectedService();
                folder = service.GetFolder("\\");
                task = TryGetTaskOrNull(folder, TaskName(sid));
                if (task == null || !IsOwned(task, sid)) return false;
                running = task.Run(null);
                return true;
            }
            catch (COMException) { return false; }
            catch (InvalidOperationException) { return false; }
            finally
            {
                ReleaseComObject((object)running); ReleaseComObject((object)task);
                ReleaseComObject((object)folder); ReleaseComObject((object)service);
            }
        }

        /// <summary>
        /// Replaces this user's tasks from before the rename (DiscordDPI-*) with PyoDPI tasks for
        /// <paramref name="executable"/>. A legacy task is only removed when its old ownership marker
        /// and principal prove it is ours. Requires elevation; failures leave the old task in place.
        /// </summary>
        internal static void MigrateLegacyTasks(string executable)
        {
            string sid = GetCurrentUserSid();
            foreach (bool launch in new[] { false, true })
            {
                string legacyName = (launch ? "DiscordDPI-Launch-" : "DiscordDPI-") + sid;
                string legacyDescription = (launch ? "DiscordDPI managed launch task " : "DiscordDPI managed startup task ") + OwnerSidPrefix + sid;
                dynamic service = null, folder = null, task = null, definition = null;
                try
                {
                    service = CreateConnectedService();
                    folder = service.GetFolder("\\");
                    task = TryGetTaskOrNull(folder, legacyName);
                    if (task == null) continue;
                    definition = task.Definition;
                    if (!HasDescription(definition, legacyDescription) || !HasCurrentUserPrincipal(definition, sid)) continue;
                    new StartupManager(executable, launch).Enable();
                    folder.DeleteTask(legacyName, 0);
                }
                catch (Exception) { } // The old task keeps working until a later start retries.
                finally
                {
                    ReleaseComObject((object)definition); ReleaseComObject((object)task);
                    ReleaseComObject((object)folder); ReleaseComObject((object)service);
                }
            }
        }

        private bool IsOwned(dynamic task, string sid)
        {
            if (!(bool)task.Enabled) return false;
            dynamic definition = task.Definition;
            try { return HasDescription(definition, Description(sid)) && HasCurrentUserPrincipal(definition, sid) && HasAction(definition, _executablePath, Argument); }
            finally { ReleaseComObject((object)definition); }
        }

        private bool IsOwnedIdentity(dynamic task, string sid)
        {
            dynamic definition = task.Definition;
            try { return HasDescription(definition, Description(sid)) && HasCurrentUserPrincipal(definition, sid); }
            finally { ReleaseComObject((object)definition); }
        }

        // --------------------------------------------------------------------
        // IStartupManager
        // --------------------------------------------------------------------

        /// <summary>
        /// Returns true only when the owned task exists for the current user and
        /// is enabled, carries our ownership marker plus SID, targets the current
        /// user principal, and launches the exact executable with --startup.
        /// Returns false when the task is simply missing.
        /// </summary>
        public bool IsEnabled()
        {
            string sid = GetCurrentUserSid();
            string taskName = TaskName(sid);

            dynamic service = null;
            dynamic folder = null;
            dynamic task = null;
            try
            {
                service = CreateConnectedService();
                folder = service.GetFolder("\\");
                task = TryGetTaskOrNull(folder, taskName);
                if (task == null)
                {
                    return false;
                }

                return IsOwned(task, sid);
            }
            catch (COMException ex)
            {
                throw DescribeComFailure("query", taskName, ex);
            }
            finally
            {
                ReleaseComObject(task);
                ReleaseComObject(folder);
                ReleaseComObject(service);
            }
        }

        /// <summary>
        /// Idempotently creates or updates the owned task. If a task with our
        /// name already exists but is not owned by this app for the current user,
        /// an exception is thrown instead of overwriting it.
        /// </summary>
        public void Enable()
        {
            string sid = GetCurrentUserSid();
            string taskName = TaskName(sid);

            dynamic service = null;
            dynamic folder = null;
            dynamic existing = null;
            dynamic definition = null;
            dynamic registered = null;
            try
            {
                service = CreateConnectedService();
                folder = service.GetFolder("\\");

                existing = TryGetTaskOrNull(folder, taskName);
                if (existing != null && !IsOwnedIdentity(existing, sid))
                {
                    throw new InvalidOperationException(string.Format(
                        CultureInfo.InvariantCulture,
                        "A scheduled task named '{0}' already exists but is not owned by PyoDPI for the current user. Refusing to overwrite a foreign task.",
                        taskName));
                }

                definition = service.NewTask(0);
                ConfigureDefinition(definition, sid);

                // TASK_LOGON_INTERACTIVE_TOKEN with a null password: no secret is
                // stored, and the task only runs while the user is interactively
                // logged on.
                registered = folder.RegisterTaskDefinition(
                    taskName,
                    definition,
                    TaskCreateOrUpdate,
                    sid,
                    null,
                    TaskLogonInteractiveToken,
                    null);
            }
            catch (COMException ex)
            {
                throw DescribeComFailure("register", taskName, ex);
            }
            finally
            {
                ReleaseComObject(registered);
                ReleaseComObject(definition);
                ReleaseComObject(existing);
                ReleaseComObject(folder);
                ReleaseComObject(service);
            }
        }

        /// <summary>
        /// Removes the owned task. Does nothing when the task is already absent.
        /// Refuses to delete a foreign task that happens to share our name.
        /// </summary>
        public void Disable()
        {
            string sid = GetCurrentUserSid();
            string taskName = TaskName(sid);

            dynamic service = null;
            dynamic folder = null;
            dynamic existing = null;
            try
            {
                service = CreateConnectedService();
                folder = service.GetFolder("\\");

                existing = TryGetTaskOrNull(folder, taskName);
                if (existing == null)
                {
                    return; // Idempotent: nothing to remove.
                }

                if (!IsOwnedIdentity(existing, sid))
                {
                    throw new InvalidOperationException(string.Format(
                        CultureInfo.InvariantCulture,
                        "Scheduled task '{0}' is not owned by PyoDPI for the current user. Refusing to delete a foreign task.",
                        taskName));
                }

                folder.DeleteTask(taskName, 0);
            }
            catch (COMException ex)
            {
                throw DescribeComFailure("delete", taskName, ex);
            }
            finally
            {
                ReleaseComObject(existing);
                ReleaseComObject(folder);
                ReleaseComObject(service);
            }
        }

        // --------------------------------------------------------------------
        // Testable helpers
        // --------------------------------------------------------------------

        /// <summary>Builds the deterministic task name for the given SID.</summary>
        internal static string BuildTaskName(string sid)
        {
            if (string.IsNullOrEmpty(sid))
            {
                throw new ArgumentException("SID must not be null or empty.", "sid");
            }

            return TaskNamePrefix + sid;
        }

        /// <summary>Builds the description carrying the ownership marker and SID.</summary>
        internal static string BuildDescription(string sid)
        {
            if (string.IsNullOrEmpty(sid))
            {
                throw new ArgumentException("SID must not be null or empty.", "sid");
            }

            return OwnershipMarker + " " + OwnerSidPrefix + sid;
        }

        /// <summary>Returns the SID of the current Windows user.</summary>
        internal static string GetCurrentUserSid()
        {
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                if (identity.User == null)
                {
                    throw new InvalidOperationException("Unable to determine the current user SID for this account.");
                }

                return identity.User.Value;
            }
        }

        /// <summary>Returns the current Windows account name (DOMAIN\user).</summary>
        internal static string GetCurrentAccountName()
        {
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                return identity.Name;
            }
        }

        /// <summary>
        /// Compares two absolute paths case-insensitively, ignoring trailing
        /// directory separators.
        /// </summary>
        internal static bool PathsEqual(string left, string right)
        {
            if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right))
            {
                return false;
            }

            string normalizedLeft = NormalizePath(left);
            string normalizedRight = NormalizePath(right);

            return string.Equals(normalizedLeft, normalizedRight, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Returns true when the argument string is exactly --startup.</summary>
        internal static bool ArgumentsEqual(string arguments)
        {
            if (arguments == null)
            {
                return false;
            }

            return string.Equals(arguments.Trim(), StartupArgument, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Returns true when a registered task is one this app owns for the
        /// current user and still points at the expected executable.
        /// </summary>
        internal static bool IsOwnedTask(dynamic task, string sid, string expectedPath)
        {
            if (!(bool)task.Enabled)
            {
                return false;
            }

            dynamic definition = task.Definition;
            try
            {
                return HasOwnershipMarker(definition, sid)
                    && HasCurrentUserPrincipal(definition, sid)
                    && HasExpectedAction(definition, expectedPath);
            }
            finally
            {
                ReleaseComObject((object)definition);
            }
        }

        /// <summary>
        /// Returns true when a registered task is owned by this app for the
        /// current user, based only on the ownership marker and principal.
        /// The enabled flag and action are intentionally not checked here so a
        /// stale or disabled but owned task can still be updated or removed.
        /// </summary>
        internal static bool IsOwnedTaskIdentity(dynamic task, string sid)
        {
            dynamic definition = task.Definition;
            try
            {
                return HasOwnershipMarker(definition, sid)
                    && HasCurrentUserPrincipal(definition, sid);
            }
            finally
            {
                ReleaseComObject((object)definition);
            }
        }

        // --------------------------------------------------------------------
        // COM plumbing
        // --------------------------------------------------------------------

        private static dynamic CreateConnectedService()
        {
            Type schedulerType = Type.GetTypeFromProgID("Schedule.Service");
            if (schedulerType == null)
            {
                throw new InvalidOperationException(
                    "The Windows Task Scheduler COM component 'Schedule.Service' is not registered on this system.");
            }

            dynamic service = Activator.CreateInstance(schedulerType);
            try { service.Connect(); return service; }
            catch { ReleaseComObject((object)service); throw; }
        }

        /// <summary>
        /// Returns the task with the given name, or null when it does not exist.
        /// A genuine COM failure (for example access denied) is rethrown.
        /// </summary>
        private static object TryGetTaskOrNull(dynamic folder, string taskName)
        {
            try
            {
                return folder.GetTask(taskName);
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            catch (COMException ex)
            {
                if (ex.HResult == HResultFileNotFound || ex.HResult == HResultPathNotFound)
                {
                    return null;
                }

                throw new InvalidOperationException(string.Format(
                    CultureInfo.InvariantCulture,
                    "Failed to read scheduled task '{0}' (HRESULT 0x{1:X8}): {2}",
                    taskName, ex.HResult, ex.Message), ex);
            }
        }

        private void ConfigureDefinition(dynamic definition, string sid)
        {
            dynamic information = null, principal = null, triggers = null, trigger = null;
            dynamic settings = null, actions = null, action = null;
            try
            {
                information = definition.RegistrationInfo;
                information.Description = Description(sid);
                information.Author = "PyoDPI";
                principal = definition.Principal;
                principal.UserId = sid;
                principal.LogonType = TaskLogonInteractiveToken;
                principal.RunLevel = TaskRunLevelHighest;
                triggers = definition.Triggers;
                triggers.Clear();
                if (!_launchTask)
                {
                    trigger = triggers.Create(TaskTriggerLogon);
                    trigger.UserId = sid;
                    trigger.Delay = LogonDelay;
                    trigger.Enabled = true;
                }
                settings = definition.Settings;
                settings.Enabled = true;
                settings.AllowDemandStart = true;
                settings.ExecutionTimeLimit = NoTimeLimit;
                settings.DisallowStartIfOnBatteries = false;
                settings.StopIfGoingOnBatteries = false;
                settings.MultipleInstances = TaskInstancesIgnoreNew;
                actions = definition.Actions;
                actions.Clear();
                action = actions.Create(TaskActionExec);
                action.Path = _executablePath;
                action.Arguments = Argument;
                action.WorkingDirectory = Path.GetDirectoryName(_executablePath);
            }
            finally
            {
                ReleaseComObject((object)action); ReleaseComObject((object)actions);
                ReleaseComObject((object)settings); ReleaseComObject((object)trigger);
                ReleaseComObject((object)triggers); ReleaseComObject((object)principal);
                ReleaseComObject((object)information);
            }
        }

        private static bool HasOwnershipMarker(dynamic definition, string sid) { return HasDescription(definition, BuildDescription(sid)); }

        private static bool HasDescription(dynamic definition, string description)
        {
            dynamic information = definition.RegistrationInfo;
            try { return string.Equals((string)information.Description, description, StringComparison.Ordinal); }
            finally { ReleaseComObject((object)information); }
        }

        private static bool HasCurrentUserPrincipal(dynamic definition, string sid)
        {
            dynamic principal = definition.Principal;
            try
            {
                string userId = principal.UserId;
                if (!MatchesCurrentUser(userId, sid))
                {
                    return false;
                }

                int logonType = (int)principal.LogonType;
                return logonType == TaskLogonInteractiveToken;
            }
            finally
            {
                ReleaseComObject((object)principal);
            }
        }

        internal static bool MatchesCurrentUser(string userId, string sid)
        {
            if (string.IsNullOrEmpty(userId))
            {
                return false;
            }

            string value = userId.Trim();
            if (string.Equals(value, sid, StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, GetCurrentAccountName(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            // The scheduler often reports a local principal as a bare user name ("user"),
            // so resolve whatever form it gives back to a SID before comparing.
            try
            {
                return string.Equals(new NTAccount(value).Translate(typeof(SecurityIdentifier)).Value, sid, StringComparison.OrdinalIgnoreCase);
            }
            catch (IdentityNotMappedException) { return false; }
            catch (SystemException) { return false; }
        }

        private static bool HasExpectedAction(dynamic definition, string expectedPath) { return HasAction(definition, expectedPath, StartupArgument); }

        private static bool HasAction(dynamic definition, string expectedPath, string argument)
        {
            dynamic actions = definition.Actions;
            try
            {
                int count = (int)actions.Count;
                if (count != 1) return false;
                for (int index = 1; index <= count; index++) // Task Scheduler collections are 1-based.
                {
                    dynamic action = actions.Item(index);
                    try
                    {
                        int actionType = (int)action.Type;
                        if (actionType != TaskActionExec)
                        {
                            continue;
                        }

                        string path = action.Path;
                        string arguments = action.Arguments;
                        if (PathsEqual(path, expectedPath) && arguments != null && string.Equals(arguments.Trim(), argument, StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }
                    finally
                    {
                        ReleaseComObject((object)action);
                    }
                }

                return false;
            }
            finally
            {
                ReleaseComObject((object)actions);
            }
        }

        private static string NormalizePath(string path)
        {
            string normalized = path;
            try
            {
                normalized = Path.GetFullPath(path);
            }
            catch (ArgumentException)
            {
                // Fall back to the raw value so the comparison still runs.
            }
            catch (NotSupportedException)
            {
                // Fall back to the raw value so the comparison still runs.
            }

            return normalized.TrimEnd('\\', '/');
        }

        private static InvalidOperationException DescribeComFailure(string action, string taskName, COMException ex)
        {
            string message = string.Format(
                CultureInfo.InvariantCulture,
                "Task Scheduler {0} failed for task '{1}' (HRESULT 0x{2:X8}): {3}",
                action, taskName, ex.HResult, ex.Message);

            if (action == "register" || action == "delete")
            {
                message += " Administrator privileges are required to manage PyoDPI scheduled tasks.";
            }

            return new InvalidOperationException(message, ex);
        }

        /// <summary>
        /// Releases a COM wrapper. Cleanup never throws over the original error.
        /// </summary>
        private static void ReleaseComObject(object comObject)
        {
            if (comObject == null)
            {
                return;
            }

            try
            {
                if (Marshal.IsComObject(comObject))
                {
                    Marshal.FinalReleaseComObject(comObject);
                }
            }
            catch (Exception)
            {
                // Deliberately ignored: never mask the original exception.
            }
        }
    }
}
