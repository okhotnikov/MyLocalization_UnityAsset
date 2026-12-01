namespace MLoc
{
    using System.Collections.Generic;
    using System.Linq;

    public static class LanguageFontFallbackList
    {
        public static bool TryRebuild<T>(IEnumerable<T> current, IEnumerable<T> previouslyAdded, IEnumerable<T> next, out List<T> result) where T : class
        {
            var previous = new HashSet<T>(previouslyAdded ?? new T[0]);
            var upcoming = new List<T>(next ?? new T[0]);
            var unique = new HashSet<T>(upcoming);
            previous.Remove(null);
            unique.Remove(null);
            result = null;
            if (previous.SetEquals(unique))
                return false;
            var rebuilt = Rebuild(current, previous, upcoming);
            if ((current ?? new T[0]).SequenceEqual(rebuilt))
                return false;
            result = rebuilt;
            return true;
        }

        public static List<T> Rebuild<T>(IEnumerable<T> current, IEnumerable<T> previouslyAdded, IEnumerable<T> next) where T : class
        {
            var previous = new HashSet<T>(previouslyAdded ?? new T[0]);
            var result = new List<T>();
            foreach (var item in current ?? new T[0])
            {
                if (!previous.Contains(item)) result.Add(item);
            }
            foreach (var item in next ?? new T[0])
            {
                if (item != null && !result.Contains(item)) result.Add(item);
            }
            return result;
        }
    }
}
