using ActivityLogger.Agent;

// One instance per user session. Starting it again (Start menu, desktop shortcut) asks the
// running instance to show its window instead.
using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ActivityLogger.Agent.Show");
using var mutex = new Mutex(true, @"Local\ActivityLogger.Agent", out var isFirst);
if (!isFirst)
{
    showSignal.Set();
    return;
}

ApplicationConfiguration.Initialize();
var background = args.Contains(Autostart.BackgroundArg, StringComparer.OrdinalIgnoreCase);
Application.Run(new TrayApp(showSignal, showWindow: !background));
