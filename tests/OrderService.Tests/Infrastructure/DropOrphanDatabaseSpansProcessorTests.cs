using System.Diagnostics;
using MicroCommerce.Observability;

namespace OrderService.Tests.Infrastructure;

public sealed class DropOrphanDatabaseSpansProcessorTests
{
    private readonly DropOrphanDatabaseSpansProcessor _processor = new();

    [Fact]
    public void DatabaseSpanWithoutParent_IsNotRecorded()
    {
        var span = NewActivity(DropOrphanDatabaseSpansProcessor.NpgsqlSourceName, parent: null);

        _processor.OnStart(span);

        Assert.False(span.Recorded);
    }

    [Fact]
    public void DatabaseSpanInsideAnOperation_IsKept()
    {
        var parent = new ActivityContext(ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom(), ActivityTraceFlags.Recorded);
        var span = NewActivity(DropOrphanDatabaseSpansProcessor.NpgsqlSourceName, parent);

        _processor.OnStart(span);

        Assert.True(span.Recorded);
    }

    [Fact]
    public void RootSpanFromAnotherSource_IsKept()
    {
        var span = NewActivity("Microsoft.AspNetCore", parent: null);

        _processor.OnStart(span);

        Assert.True(span.Recorded);
    }

    private static Activity NewActivity(string sourceName, ActivityContext? parent)
    {
        using var source = new ActivitySource(sourceName);
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == sourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);

        var activity = parent is null
            ? source.StartActivity("postgresql", ActivityKind.Client, parentContext: default)
            : source.StartActivity("postgresql", ActivityKind.Client, parent.Value);

        // Sem Activity.Current interferindo: a raiz não pode herdar o span de outro teste.
        activity!.Stop();
        return activity;
    }
}
