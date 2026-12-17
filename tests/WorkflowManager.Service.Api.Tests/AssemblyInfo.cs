// The API tests share one PostgreSQL database: one test truncates the tables while
// another writes to them, so they must not run in parallel.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
