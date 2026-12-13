namespace SaleProducts.Tests;

[Trait("Category", "ExternalIntegration")]
public sealed class KafkaParallelWorkTests(KafkaParallelFixture fixture) : IClassFixture<KafkaParallelFixture>
{
    private readonly ParallelWorkScenarios scenarios = new(fixture);

    [KafkaParallelFact]
    public Task Given_one_external_event_When_Kafka_delivers_Then_two_original_event_handlers_overlap_in_independent_scopes() =>
        scenarios.VerifyOverlapAsync();

    [KafkaParallelFact]
    public Task Given_statistics_fails_once_When_external_event_handlers_retry_Then_successful_audit_does_not_run_again() =>
        scenarios.VerifyIndependentRetryAsync();

    [KafkaParallelFact]
    public Task Given_WhenAll_event_from_Kafka_When_statistics_fails_Then_whole_delivery_retries_both_branches() =>
        scenarios.VerifyWholeDeliveryRetryAsync();

    [KafkaParallelFact]
    public Task Given_duplicate_external_events_When_both_handlers_receive_each_delivery_Then_each_effect_is_applied_once() =>
        scenarios.VerifyReplayAsync();
}
