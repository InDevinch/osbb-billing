namespace OsbbBilling.Tests;

// Кожен SQL-тест має власну БД, але використовує спільний локальний сервер.
[CollectionDefinition("SQL Server", DisableParallelization = true)]
public class SqlServerCollection;
