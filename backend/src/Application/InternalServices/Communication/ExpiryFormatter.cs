namespace UKPS.Api.Application.InternalServices.Communication;

internal static class ExpiryFormatter
{
    public static string Format(TimeSpan expiry)
    {
        var totalMinutes = (int)Math.Round(expiry.TotalMinutes);
        if (totalMinutes >= 60 && totalMinutes % 60 == 0)
        {
            var hours = totalMinutes / 60;
            return hours == 1 ? "1 hour" : $"{hours} hours";
        }

        return totalMinutes == 1 ? "1 minute" : $"{totalMinutes} minutes";
    }
}
