using ActivityLogger.Agent;

// One instance per user session.
using var mutex = new Mutex(true, @"Local\ActivityLogger.Agent", out var isFirst);
if (!isFirst) return;

ApplicationConfiguration.Initialize();
Application.Run(new TrayApp());
