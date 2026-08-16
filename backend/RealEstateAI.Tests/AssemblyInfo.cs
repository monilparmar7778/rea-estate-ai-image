using Xunit;

// Integration tests here spin up a real ASP.NET Core host (WebApplicationFactory)
// per test class, all pointed at the same physical Postgres test database
// (realestateai_test). xUnit's default parallelization runs each test class
// concurrently, which under load intermittently exhausted Postgres
// connections/timed out requests mid-run - surfacing as flaky failures
// unrelated to any actual application bug (a request would occasionally get
// a 500/unexpected response under connection pressure, breaking JSON
// deserialization or landing on the wrong status code). Disabling
// cross-class parallelization trades some wall-clock time for reliable,
// reproducible runs against the one shared database - the standard fix for
// this exact scenario.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
