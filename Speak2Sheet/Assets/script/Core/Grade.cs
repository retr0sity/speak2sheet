using System.Globalization;
using System.Text.RegularExpressions;

namespace Speak2Sheet
{
    public static class Grade
    {
        public const decimal Min = 0m;
        public const decimal Max = 10m;

        /// <summary>
        /// Reads a grade written with either decimal separator ("7.5" or "7,5").
        /// Fails for anything that is not a plain number between Min and Max.
        /// </summary>
        public static bool TryParse(string text, out decimal grade)
        {
            grade = 0m;
            string trimmed = (text ?? "").Trim();
            if (!Regex.IsMatch(trimmed, @"^[0-9]{1,3}([.,][0-9]{1,2})?$")) return false;

            decimal value = decimal.Parse(trimmed.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            if (value < Min || value > Max) return false;

            grade = value;
            return true;
        }
    }
}
