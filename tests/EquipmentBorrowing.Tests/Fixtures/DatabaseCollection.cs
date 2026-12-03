using Xunit;

namespace EquipmentBorrowing.Tests.Fixtures;

[CollectionDefinition("PostgresIntegration", DisableParallelization = true)]
public sealed class DatabaseCollection : ICollectionFixture<PostgresApiFactory>
{
}
