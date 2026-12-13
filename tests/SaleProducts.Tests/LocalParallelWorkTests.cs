namespace SaleProducts.Tests;

public sealed class LocalParallelWorkTests(LocalParallelFixture fixture) : IClassFixture<LocalParallelFixture>
{
    private readonly ParallelWorkScenarios scenarios = new(fixture);

    [Fact]
    public Task Given_one_local_event_When_local_queue_delivers_Then_two_original_event_handlers_overlap_in_independent_scopes() =>
        scenarios.VerifyOverlapAsync();

    [Fact]
    public Task Given_statistics_fails_once_When_local_event_handlers_retry_Then_successful_audit_does_not_run_again() =>
        scenarios.VerifyIndependentRetryAsync();

    [Fact]
    public Task Given_WhenAll_event_from_local_queue_When_statistics_fails_Then_whole_delivery_retries_both_branches() =>
        scenarios.VerifyWholeDeliveryRetryAsync();

    [Fact]
    public Task Given_duplicate_local_events_When_both_handlers_receive_each_delivery_Then_each_effect_is_applied_once() =>
        scenarios.VerifyReplayAsync();
}
