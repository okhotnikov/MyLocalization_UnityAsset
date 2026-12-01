namespace MLoc.Editor
{
    using System;

    public static class LocalizationFontSizing
    {
        public static int ResolvePointSize(int requested, float referencePointSize)
        {
            if (requested < -1 || referencePointSize <= 0 || float.IsNaN(referencePointSize) || float.IsInfinity(referencePointSize))
                throw new ArgumentException("Point size must be -1 (auto), 0 (reference face size), or positive, with a valid reference face size.");
            return requested == 0 ? Math.Max(1, (int)Math.Round(referencePointSize, MidpointRounding.AwayFromZero)) : requested;
        }

        public static int CalculatePadding(int requested, int pointSize, int referencePadding, float referencePointSize)
        {
            if (requested < 0 || pointSize <= 0 || referencePadding < 0 || referencePointSize <= 0 || float.IsNaN(referencePointSize) || float.IsInfinity(referencePointSize))
                throw new ArgumentException("Padding must be non-negative and sampling point sizes must be positive.");
            return requested > 0 ? requested : Math.Max(1, (int)Math.Round(referencePadding * (double)pointSize / referencePointSize, MidpointRounding.AwayFromZero));
        }
    }
}
