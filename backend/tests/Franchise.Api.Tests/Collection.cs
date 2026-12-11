namespace Franchise.Api.Tests;

/// <summary>Test classes share one PostgreSQL test database, so they run one at a time.</summary>
[CollectionDefinition("db", DisableParallelization = true)]
public class DbCollection;
