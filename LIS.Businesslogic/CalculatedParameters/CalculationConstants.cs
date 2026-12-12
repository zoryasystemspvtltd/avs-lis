namespace LIS.BusinessLogic.CalculatedParameters
{
    /// <summary>
    /// Provenance written only on new rows. Null on a stored row means unknown legacy data.
    /// </summary>
    public static class ResultValueOrigin
    {
        public const string Analyzer = "Analyzer";
        public const string Manual = "Manual";
        public const string LmsCalculated = "LmsCalculated";
    }

    public static class CalculationStatusNames
    {
        public const string Success = "Success";
        public const string Failed = "Failed";
    }

    /// <summary>
    /// Supported decimal rounding modes. The laboratory chooses one per mapping.
    /// These names are technical .NET rounding behaviors, not a clinical convention.
    /// </summary>
    public static class RoundingModeNames
    {
        public const string AwayFromZero = "AwayFromZero";
        public const string ToEven = "ToEven";
        public const string TowardZero = "TowardZero";
        public const string TowardPositive = "TowardPositive";
        public const string TowardNegative = "TowardNegative";

        public static readonly string[] All =
        {
            AwayFromZero,
            ToEven,
            TowardZero,
            TowardPositive,
            TowardNegative
        };

        /// <summary>Technical upper bound so formatting cannot request an absurd scale. Not a clinical default.</summary>
        public const int MaxDisplayDecimalPlaces = 10;
    }
}
