using LIS.Masters.Tests.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Configuration;

namespace LIS.Masters.Tests.Infrastructure
{
    [TestClass]
    public class TestDatabaseGuardTests
    {
        private const string Isolated =
            "Server=.\\SQLEXPRESS;Database=ZoryaLMS_QA;Trusted_Connection=True;";
        private const string Operational =
            "Server=.\\SQLEXPRESS;Database=ZoryaLMS;Trusted_Connection=True;";

        [TestMethod]
        public void Operational_Catalog_Is_Blocked_Even_When_Allow_Flag_Is_Set()
        {
            var decision = TestDatabaseGuard.Evaluate(Operational, "true", ".\\SQLEXPRESS", "ZoryaLMS");
            Assert.IsFalse(decision.IsAllowed);
            StringAssert.Contains(decision.Reason, "ZoryaLMS");
        }

        [TestMethod]
        public void Missing_Configuration_Is_Blocked()
        {
            var decision = TestDatabaseGuard.Evaluate(null, "true", ".\\SQLEXPRESS", "ZoryaLMS_QA");
            Assert.IsFalse(decision.IsAllowed);
            StringAssert.Contains(decision.Reason, "missing");
        }

        [TestMethod]
        public void Unauthorized_Catalog_Is_Blocked()
        {
            var decision = TestDatabaseGuard.Evaluate(Isolated, "true", ".\\SQLEXPRESS", "OtherCatalog");
            Assert.IsFalse(decision.IsAllowed);
            StringAssert.Contains(decision.Reason, "catalog");
        }

        [TestMethod]
        public void Unauthorized_Server_Is_Blocked()
        {
            var decision = TestDatabaseGuard.Evaluate(Isolated, "true", "OTHERHOST\\SQLEXPRESS", "ZoryaLMS_QA");
            Assert.IsFalse(decision.IsAllowed);
            StringAssert.Contains(decision.Reason, "SQL Server");
        }

        [TestMethod]
        public void Missing_Allow_Flag_Is_Blocked()
        {
            var decision = TestDatabaseGuard.Evaluate(Isolated, null, ".\\SQLEXPRESS", "ZoryaLMS_QA");
            Assert.IsFalse(decision.IsAllowed);
        }

        [TestMethod]
        public void Authorized_Isolated_Catalog_Is_Allowed_Without_Connecting()
        {
            var decision = TestDatabaseGuard.Evaluate(Isolated, "true", ".\\SQLEXPRESS", "ZoryaLMS_QA");
            Assert.IsTrue(decision.IsAllowed);
            Assert.AreEqual("ZoryaLMS_QA", decision.Catalog);
        }

        [TestMethod]
        public void Connected_Operational_Catalog_Is_Blocked()
        {
            var configured = TestDatabaseGuard.Evaluate(Isolated, "true", ".\\SQLEXPRESS", "ZoryaLMS_QA");
            var connected = TestDatabaseGuard.VerifyConnectedTarget("HOST\\SQLEXPRESS", "ZoryaLMS", configured);
            Assert.IsFalse(connected.IsAllowed);
        }

        [TestMethod]
        public void Runtime_Configuration_Blocks_Operational_ZoryaLMS_Without_Opening_It()
        {
            var operational = TestDatabaseGuard.Evaluate(
                Operational,
                "true",
                ".\\SQLEXPRESS",
                "ZoryaLMS");
            Assert.IsFalse(operational.IsAllowed);

            var runtime = ConfigurationManager.ConnectionStrings["DefaultConnection"];
            Assert.IsNotNull(runtime);
            var builder = new System.Data.SqlClient.SqlConnectionStringBuilder(runtime.ConnectionString);
            if (TestDatabaseGuard.IsOperationalCatalog(builder.InitialCatalog))
            {
                Assert.IsFalse(TestDatabaseGuard.EvaluateRuntime().IsAllowed);
                TestServiceFactory factory;
                string error;
                Assert.IsFalse(TestServiceFactory.TryCreate(out factory, out error));
                Assert.IsNull(factory);
            }
            else
            {
                StringAssert.Contains(builder.InitialCatalog, "QA");
                var withoutAllow = TestDatabaseGuard.Evaluate(runtime.ConnectionString, null, builder.DataSource, builder.InitialCatalog);
                Assert.IsFalse(withoutAllow.IsAllowed);
            }
        }

        [TestMethod]
        public void Assembly_Initialization_Does_Not_Authorize_Operational_Database()
        {
            var runtime = ConfigurationManager.ConnectionStrings["DefaultConnection"];
            var builder = new System.Data.SqlClient.SqlConnectionStringBuilder(runtime.ConnectionString);
            if (TestDatabaseGuard.IsOperationalCatalog(builder.InitialCatalog)
                || !string.Equals(Environment.GetEnvironmentVariable(TestDatabaseGuard.AllowEnvironmentVariable), "true", StringComparison.OrdinalIgnoreCase))
            {
                Assert.IsFalse(IntegrationTestBase.DatabaseAvailable);
                Assert.IsFalse(string.IsNullOrWhiteSpace(IntegrationTestBase.DatabaseError));
            }
            else
            {
                Assert.IsTrue(IntegrationTestBase.DatabaseAvailable);
            }
        }

        [TestMethod]
        public void Pure_Unit_Evaluation_Does_Not_Require_A_QA_Database()
        {
            var decision = TestDatabaseGuard.Evaluate(Operational, null, null, null);
            Assert.IsFalse(decision.IsAllowed);
        }
    }
}
