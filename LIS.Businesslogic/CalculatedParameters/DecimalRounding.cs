using System;
using System.Globalization;

namespace LIS.BusinessLogic.CalculatedParameters
{
    public static class DecimalRounding
    {
        public static bool IsSupportedMode(string mode)
        {
            if (string.IsNullOrWhiteSpace(mode))
            {
                return false;
            }

            foreach (var name in RoundingModeNames.All)
            {
                if (string.Equals(name, mode.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public static string CanonicalMode(string mode)
        {
            if (string.IsNullOrWhiteSpace(mode))
            {
                return null;
            }

            foreach (var name in RoundingModeNames.All)
            {
                if (string.Equals(name, mode.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return name;
                }
            }

            return null;
        }

        public static decimal Round(decimal value, int decimalPlaces, string mode)
        {
            if (decimalPlaces < 0 || decimalPlaces > RoundingModeNames.MaxDisplayDecimalPlaces)
            {
                throw new ArgumentOutOfRangeException(nameof(decimalPlaces));
            }

            var canonical = CanonicalMode(mode);
            if (canonical == null)
            {
                throw new ArgumentException("Rounding mode is not supported.", nameof(mode));
            }

            switch (canonical)
            {
                case RoundingModeNames.AwayFromZero:
                    return decimal.Round(value, decimalPlaces, MidpointRounding.AwayFromZero);
                case RoundingModeNames.ToEven:
                    return decimal.Round(value, decimalPlaces, MidpointRounding.ToEven);
                case RoundingModeNames.TowardZero:
                    return TowardZero(value, decimalPlaces);
                case RoundingModeNames.TowardPositive:
                    return Directed(value, decimalPlaces, towardPositive: true);
                case RoundingModeNames.TowardNegative:
                    return Directed(value, decimalPlaces, towardPositive: false);
                default:
                    throw new ArgumentException("Rounding mode is not supported.", nameof(mode));
            }
        }

        public static string Format(decimal value, int decimalPlaces, string mode)
        {
            var rounded = Round(value, decimalPlaces, mode);
            if (rounded == 0)
            {
                rounded = 0;
            }

            return rounded.ToString("F" + decimalPlaces.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }

        public static bool TryParseInvariant(string text, out decimal value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            var trimmed = text.Trim();
            if (trimmed.IndexOf(',') >= 0 || trimmed.IndexOf('<') >= 0 || trimmed.IndexOf('>') >= 0)
            {
                return false;
            }

            return decimal.TryParse(trimmed, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
        }

        private static decimal TowardZero(decimal value, int decimalPlaces)
        {
            var factor = Factor(decimalPlaces);
            return decimal.Truncate(value * factor) / factor;
        }

        private static decimal Directed(decimal value, int decimalPlaces, bool towardPositive)
        {
            var factor = Factor(decimalPlaces);
            var scaled = value * factor;
            var truncated = decimal.Truncate(scaled);
            if (scaled == truncated)
            {
                return truncated / factor;
            }

            if (towardPositive && scaled > truncated)
            {
                truncated += 1;
            }
            else if (!towardPositive && scaled < truncated)
            {
                truncated -= 1;
            }

            return truncated / factor;
        }

        private static decimal Factor(int decimalPlaces)
        {
            decimal factor = 1;
            for (var i = 0; i < decimalPlaces; i++)
            {
                factor *= 10;
            }

            return factor;
        }
    }
}
