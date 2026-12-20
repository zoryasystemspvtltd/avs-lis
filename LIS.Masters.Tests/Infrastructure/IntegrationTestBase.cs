using LIS.DtoModel.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;

namespace LIS.Masters.Tests.Infrastructure
{
    [TestClass]
    public abstract class IntegrationTestBase
    {
        internal static bool DatabaseAvailable;
        internal static string DatabaseError;
        protected TestServiceFactory Services;

        [TestInitialize]
        public void TestInitialize()
        {
            var decision = TestDatabaseGuard.EvaluateRuntime();
            if (!decision.IsAllowed || !DatabaseAvailable)
            {
                Assert.Inconclusive($"Integration database unavailable: {decision.Reason ?? DatabaseError}");
            }

            if (!TestServiceFactory.TryCreate(out var factory, out var error))
            {
                Assert.Inconclusive($"Cannot connect to the authorized test database: {error}");
            }

            Services = factory;
        }

        [TestCleanup]
        public void TestCleanup()
        {
            var decision = TestDatabaseGuard.EvaluateRuntime();
            if (!decision.IsAllowed)
            {
                Services?.Dispose();
                Services = null;
                return;
            }

            Services?.Dispose();
            Services = null;
        }

        /// <summary>Generates a unique code within master MaxLength(20); department MaxLength(15).</summary>
        protected static string UniqueCode(string prefix = "UT", int maxLength = 20)
        {
            var suffix = Guid.NewGuid().ToString("N").Substring(0, 6);
            var code = $"{prefix}{suffix}";
            return code.Length <= maxLength ? code : code.Substring(0, maxLength);
        }

        protected int CreateIsolatedTest()
        {
            var dept = Services.Department.Get().First();
            var specimen = Services.Specimen.Get().Cast<HISSpecimenMaster>().First();
            var code = UniqueCode("TST");
            return (int)Services.HisTest.Add(MasterTestDataBuilder.HisTest(code, dept.Code, specimen.Code));
        }

        protected int EnsureTestWithStandardRate(decimal rate, out int rateId)
        {
            var testId = CreateIsolatedTest();
            rateId = (int)Services.TestRate.Add(MasterTestDataBuilder.StandardRate(testId, rate));
            return testId;
        }
    }
}
