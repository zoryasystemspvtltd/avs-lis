using System;
using System.Configuration;
using System.Data.SqlClient;

namespace LIS.Masters.Tests.Infrastructure
{
    /// <summary>
    /// Fail-closed gate for database-backed tests. Reachability is not authorization.
    /// Operational ZoryaLMS is never an authorized test catalog.
    /// </summary>
    public static class TestDatabaseGuard
    {
        public const string OperationalCatalog = "ZoryaLMS";
        public const string AllowEnvironmentVariable = "ZORYA_ALLOW_TEST_DATABASE";
        public const string ServerEnvironmentVariable = "ZORYA_TEST_SERVER";
        public const string CatalogEnvironmentVariable = "ZORYA_TEST_CATALOG";

        public static TestDatabaseDecision EvaluateRuntime()
        {
            var connection = ConfigurationManager.ConnectionStrings["DefaultConnection"];
            return Evaluate(
                connection == null ? null : connection.ConnectionString,
                Environment.GetEnvironmentVariable(AllowEnvironmentVariable),
                Environment.GetEnvironmentVariable(ServerEnvironmentVariable),
                Environment.GetEnvironmentVariable(CatalogEnvironmentVariable));
        }

        public static TestDatabaseDecision Evaluate(
            string connectionString,
            string allowFlag,
            string authorizedServer,
            string authorizedCatalog)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return TestDatabaseDecision.Blocked("Test database configuration is missing.");
            }

            SqlConnectionStringBuilder builder;
            try
            {
                builder = new SqlConnectionStringBuilder(connectionString);
            }
            catch (Exception)
            {
                return TestDatabaseDecision.Blocked("Test database configuration is invalid.");
            }

            var configuredServer = (builder.DataSource ?? string.Empty).Trim();
            var configuredCatalog = (builder.InitialCatalog ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(configuredServer) || string.IsNullOrWhiteSpace(configuredCatalog))
            {
                return TestDatabaseDecision.Blocked("Test database configuration is invalid.");
            }

            if (IsOperationalCatalog(configuredCatalog))
            {
                return TestDatabaseDecision.Blocked("Operational database ZoryaLMS is prohibited for automated database-backed testing.");
            }

            if (!string.Equals(allowFlag, "true", StringComparison.OrdinalIgnoreCase))
            {
                return TestDatabaseDecision.Blocked("Database-backed testing requires ZORYA_ALLOW_TEST_DATABASE=true.");
            }

            if (string.IsNullOrWhiteSpace(authorizedServer) || string.IsNullOrWhiteSpace(authorizedCatalog))
            {
                return TestDatabaseDecision.Blocked("Authorized test server and catalog are required.");
            }

            if (IsOperationalCatalog(authorizedCatalog))
            {
                return TestDatabaseDecision.Blocked("Operational database ZoryaLMS is prohibited for automated database-backed testing.");
            }

            if (!string.Equals(configuredCatalog, authorizedCatalog.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return TestDatabaseDecision.Blocked("Configured catalog is not the authorized test catalog.");
            }

            if (!string.Equals(configuredServer, authorizedServer.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return TestDatabaseDecision.Blocked("Configured SQL Server instance is not the authorized test server.");
            }

            return TestDatabaseDecision.Allowed(configuredServer, configuredCatalog);
        }

        public static TestDatabaseDecision VerifyConnectedTarget(
            string actualServer,
            string actualCatalog,
            TestDatabaseDecision configuredDecision)
        {
            if (configuredDecision == null || !configuredDecision.IsAllowed)
            {
                return configuredDecision ?? TestDatabaseDecision.Blocked("Test database configuration is missing.");
            }

            if (IsOperationalCatalog(actualCatalog))
            {
                return TestDatabaseDecision.Blocked("Connected catalog is operational ZoryaLMS.");
            }

            if (!string.Equals((actualCatalog ?? string.Empty).Trim(), configuredDecision.Catalog, StringComparison.OrdinalIgnoreCase))
            {
                return TestDatabaseDecision.Blocked("Connected catalog does not match the authorized test catalog.");
            }

            if (!ServerMatches(actualServer, configuredDecision.Server))
            {
                return TestDatabaseDecision.Blocked("Connected SQL Server instance does not match the authorized test server.");
            }

            return configuredDecision;
        }

        public static bool IsOperationalCatalog(string catalog)
        {
            return string.Equals((catalog ?? string.Empty).Trim(), OperationalCatalog, StringComparison.OrdinalIgnoreCase);
        }

        private static bool ServerMatches(string actualServer, string authorizedServer)
        {
            var actual = (actualServer ?? string.Empty).Trim();
            var authorized = (authorizedServer ?? string.Empty).Trim();
            if (string.Equals(actual, authorized, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var authorizedInstance = InstanceName(authorized);
            var actualInstance = InstanceName(actual);
            return !string.IsNullOrWhiteSpace(authorizedInstance)
                && string.Equals(authorizedInstance, actualInstance, StringComparison.OrdinalIgnoreCase)
                && IsLocalAlias(authorized);
        }

        private static bool IsLocalAlias(string server)
        {
            var host = HostName(server);
            return host == "."
                || host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                || host.Equals("(local)", StringComparison.OrdinalIgnoreCase)
                || host.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
        }

        private static string HostName(string server)
        {
            var value = server ?? string.Empty;
            var slash = value.IndexOf('\\');
            return slash < 0 ? value : value.Substring(0, slash);
        }

        private static string InstanceName(string server)
        {
            var value = server ?? string.Empty;
            var slash = value.IndexOf('\\');
            return slash < 0 ? string.Empty : value.Substring(slash + 1);
        }
    }

    public sealed class TestDatabaseDecision
    {
        public bool IsAllowed { get; private set; }
        public string Reason { get; private set; }
        public string Server { get; private set; }
        public string Catalog { get; private set; }

        public static TestDatabaseDecision Allowed(string server, string catalog)
        {
            return new TestDatabaseDecision
            {
                IsAllowed = true,
                Server = server,
                Catalog = catalog,
                Reason = null
            };
        }

        public static TestDatabaseDecision Blocked(string reason)
        {
            return new TestDatabaseDecision
            {
                IsAllowed = false,
                Reason = reason
            };
        }
    }
}
