using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Sunmeat.Flux;

/// <summary>
/// Provides opt-in .NET activity and metric instruments for Flux dispatch.
/// Instruments never configure listeners, exporters, or telemetry transmission.
/// </summary>
public static class FluxDiagnostics
{
    /// <summary>The activity source name used by Flux.</summary>
    public const string ActivitySourceName = "Sunmeat.Flux";

    /// <summary>The meter name used by Flux.</summary>
    public const string MeterName = "Sunmeat.Flux";

    private static readonly ActivitySource Source = new(ActivitySourceName, "1.0.0");
    private static readonly Meter InstrumentMeter = new(MeterName, "1.0.0");
    private static readonly Counter<long> Requests = InstrumentMeter.CreateCounter<long>(
        "flux.requests",
        description: "Number of scalar and streaming request dispatches.");
    private static readonly Histogram<double> RequestDuration = InstrumentMeter.CreateHistogram<double>(
        "flux.request.duration",
        "ms",
        "Duration of scalar request handling and complete stream enumeration.");
    private static readonly Counter<long> RequestErrors = InstrumentMeter.CreateCounter<long>(
        "flux.request.errors",
        description: "Number of failed request dispatches.");
    private static readonly Counter<long> RequestCancellations = InstrumentMeter.CreateCounter<long>(
        "flux.request.cancellations",
        description: "Number of canceled request dispatches.");
    private static readonly Counter<long> Publications = InstrumentMeter.CreateCounter<long>(
        "flux.event.publications",
        description: "Number of event publication attempts.");
    private static readonly Counter<long> SubscriberErrors = InstrumentMeter.CreateCounter<long>(
        "flux.event.subscriber.errors",
        description: "Number of failed event subscriber invocations.");

    internal static FluxOperationMeasurement StartRequest(HandlerKind kind, bool streaming)
    {
        var messageKind = kind.ToString().ToLowerInvariant();
        var dispatchMode = streaming ? "stream" : "request";
        Requests.Add(1, new KeyValuePair<string, object?>("flux.message.kind", messageKind));
        var activity = Source.StartActivity(
            streaming ? "flux.stream" : "flux.request",
            ActivityKind.Internal);
        activity?.SetTag("flux.message.kind", messageKind);
        activity?.SetTag("flux.dispatch.mode", dispatchMode);
        return new FluxOperationMeasurement(activity, messageKind, dispatchMode);
    }

    internal static FluxPublicationMeasurement StartPublication()
    {
        Publications.Add(1);
        var activity = Source.StartActivity("flux.event.publish", ActivityKind.Internal);
        activity?.SetTag("flux.dispatch.mode", "publish");
        return new FluxPublicationMeasurement(activity);
    }

    internal static void RecordSubscriberErrors(int count)
    {
        if (count > 0)
        {
            SubscriberErrors.Add(count);
        }
    }

    internal sealed class FluxOperationMeasurement(
        Activity? activity,
        string messageKind,
        string dispatchMode) : IDisposable
    {
        private readonly long _startedAt = Stopwatch.GetTimestamp();
        private int _completed;

        internal void Complete()
        {
            if (Interlocked.Exchange(ref _completed, 1) != 0)
            {
                return;
            }

            var elapsed = Stopwatch.GetElapsedTime(_startedAt).TotalMilliseconds;
            RequestDuration.Record(
                elapsed,
                new KeyValuePair<string, object?>("flux.message.kind", messageKind),
                new KeyValuePair<string, object?>("flux.dispatch.mode", dispatchMode));
            activity?.SetStatus(ActivityStatusCode.Ok);
        }

        internal void Fail(Exception exception, bool canceled)
        {
            if (Interlocked.Exchange(ref _completed, 1) != 0)
            {
                return;
            }

            var elapsed = Stopwatch.GetElapsedTime(_startedAt).TotalMilliseconds;
            RequestDuration.Record(
                elapsed,
                new KeyValuePair<string, object?>("flux.message.kind", messageKind),
                new KeyValuePair<string, object?>("flux.dispatch.mode", dispatchMode));
            if (canceled)
            {
                RequestCancellations.Add(1, new KeyValuePair<string, object?>(
                    "flux.message.kind",
                    messageKind));
                activity?.SetStatus(ActivityStatusCode.Error, "canceled");
            }
            else
            {
                RequestErrors.Add(1, new KeyValuePair<string, object?>(
                    "flux.message.kind",
                    messageKind));
                activity?.SetStatus(ActivityStatusCode.Error, exception.GetType().FullName);
            }
        }

        public void Dispose() => activity?.Dispose();
    }

    internal sealed class FluxPublicationMeasurement(Activity? activity) : IDisposable
    {
        internal void Complete(PublicationReport report)
        {
            var errors = report.Results.Count(result => result.Status == PublicationStatus.Failed);
            RecordSubscriberErrors(errors);
            if (errors > 0)
            {
                activity?.SetStatus(ActivityStatusCode.Error, "subscriber failure");
            }
            else if (report.CancellationRequested)
            {
                activity?.SetStatus(ActivityStatusCode.Error, "canceled");
            }
            else
            {
                activity?.SetStatus(ActivityStatusCode.Ok);
            }
        }

        internal void Fail(Exception exception) =>
            activity?.SetStatus(ActivityStatusCode.Error, exception.GetType().FullName);

        public void Dispose() => activity?.Dispose();
    }
}
