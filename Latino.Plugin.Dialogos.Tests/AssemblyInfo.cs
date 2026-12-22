using Xunit;

// El plugin mantiene configuración estática: los tests se ejecutan en serie.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
