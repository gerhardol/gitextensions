// The original idea and the implementation are borrowed from  https://github.com/NuGetPackageExplorer/NuGetPackageExplorer
// Credits to https://github.com/clairernovotny

using System.Runtime.CompilerServices;
using GitCommands;
using Microsoft.ApplicationInsights;
using Microsoft.ApplicationInsights.Extensibility;

namespace GitUI.Infrastructure.Telemetry;

public static class DiagnosticsClient
{
    private static bool _initialized;
    private static bool _isDirty;

    private static bool Enabled => _initialized && (AppSettings.TelemetryEnabled.Value ?? false);

    public static void Initialize(bool isDirty)
    {
        _isDirty = isDirty;

        Application.ApplicationExit += (s, e) =>
        {
            TrackEvent("AppExit");
            OnExit();
        };

        _initialized = true;
    }

    public static void TrackEvent(string eventName, IDictionary<string, string>? properties = null, IDictionary<string, double>? metrics = null)
    {
        if (!Enabled)
        {
            return;
        }

        TrackEventCore(eventName, properties, metrics);
    }

    public static void TrackTrace(string evt)
    {
        if (!Enabled)
        {
            return;
        }

        TrackTraceCore(evt);
    }

    public static void Notify(Exception exception)
    {
        if (!Enabled)
        {
            return;
        }

        NotifyCore(exception);
    }

    public static void TrackPageView(string pageName)
    {
        if (!Enabled)
        {
            return;
        }

        TrackPageViewCore(pageName);
    }

    private static void OnExit()
    {
        if (!Enabled)
        {
            return;
        }

        FlushCore();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void TrackEventCore(string eventName, IDictionary<string, string>? properties, IDictionary<string, double>? metrics)
        => ClientHolder.GetOrCreate(_isDirty).TrackEvent(eventName, properties, metrics);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void TrackTraceCore(string evt)
        => ClientHolder.GetOrCreate(_isDirty).TrackTrace(evt);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void NotifyCore(Exception exception)
        => ClientHolder.GetOrCreate(_isDirty).TrackException(exception);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void TrackPageViewCore(string pageName)
        => ClientHolder.GetOrCreate(_isDirty).TrackPageView(pageName);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void FlushCore()
    {
        ClientHolder.FlushIfCreated();
    }

    // Separate type so Microsoft.ApplicationInsights is not loaded or initialized when telemetry is disabled.
    private static class ClientHolder
    {
        private static readonly Lock _lock = new();
        private static TelemetryClient? _client;

        public static TelemetryClient GetOrCreate(bool isDirty)
        {
            TelemetryClient? client = Volatile.Read(ref _client);
            if (client is not null)
            {
                return client;
            }

            lock (_lock)
            {
                if (_client is not null)
                {
                    return _client;
                }

                TelemetryConfiguration configuration = TelemetryConfiguration.CreateDefault();
                configuration.TelemetryInitializers.Add(new AppEnvironmentTelemetryInitializer());
                configuration.TelemetryInitializers.Add(new AppInfoTelemetryInitializer(isDirty));
                configuration.TelemetryInitializers.Add(new MonitorsTelemetryInitializer());
                configuration.TelemetryInitializers.Add(new ThemingTelemetryInitializer());

                client = new TelemetryClient(configuration);

                // override capture of the hostname
                // https://github.com/Microsoft/ApplicationInsights-dotnet/blob/80025b5d79cc52485510d422cfa5a0a8159dac83/src/Microsoft.ApplicationInsights/TelemetryClient.cs#L544
                client.Context.Cloud.RoleInstance = AppSettings.ApplicationName;
                client.Context.Cloud.RoleName = AppSettings.ApplicationName;

                Volatile.Write(ref _client, client);
                return client;
            }
        }

        public static void FlushIfCreated()
        {
            TelemetryClient? client = Volatile.Read(ref _client);
            if (client is null)
            {
                return;
            }

            client.Flush();

            // Allow time for flushing:
            Thread.Sleep(1000);
        }
    }
}
