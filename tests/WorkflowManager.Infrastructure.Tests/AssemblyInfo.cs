// The integration tests share one PostgreSQL database and truncate it before each test,
// so they must not run in parallel.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
