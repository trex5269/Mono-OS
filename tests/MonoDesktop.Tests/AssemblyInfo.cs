using Xunit;

// Тесты Mono работают с общепроцессным состоянием Core
// (журнал VersionedFile.Healings, статические кэши), поэтому классы
// выполняются последовательно — иначе возникает гонка за глобальный журнал.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
