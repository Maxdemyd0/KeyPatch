using System.Runtime.InteropServices;

namespace KeyPatch.Windows.Spelling;

internal static class WindowsSpellChecker
{
    private static readonly Guid FactoryClassId =
        new("7AB36653-1796-484B-BDFA-E74F1DB7C1DC");

    public static string? GetConservativeSuggestion(string word)
    {
        if (word.Length < 4 || !word.All(char.IsLetter))
        {
            return null;
        }

        object? factoryObject = null;
        ISpellChecker? checker = null;
        IEnumSpellingError? spellingErrors = null;
        ISpellingError? spellingError = null;
        IEnumString? suggestions = null;

        try
        {
            Type factoryType = Type.GetTypeFromCLSID(FactoryClassId, throwOnError: true)!;
            factoryObject = Activator.CreateInstance(factoryType);
            ISpellCheckerFactory factory = (ISpellCheckerFactory)factoryObject!;

            int supportResult = factory.IsSupported("en-US", out bool isSupported);
            int createResult = factory.CreateSpellChecker("en-US", out checker);
            if (supportResult < 0 || !isSupported || createResult < 0 || checker is null)
            {
                return null;
            }

            if (checker.Check(word, out spellingErrors) < 0 ||
                spellingErrors.Next(out spellingError) != 0 ||
                spellingError is null)
            {
                return null;
            }

            int result = checker.Suggest(word, out suggestions);
            if (result < 0 || suggestions is null)
            {
                return null;
            }

            int nextResult = suggestions.Next(1, out string suggestion, out int fetchedCount);
            if (nextResult != 0 || fetchedCount != 1)
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(suggestion) ||
                suggestion.Equals(word, StringComparison.OrdinalIgnoreCase) ||
                !suggestion.All(char.IsLetter))
            {
                return null;
            }

            int maximumDistance = word.Length >= 8 ? 2 : 1;
            return GetEditDistance(word, suggestion) <= maximumDistance
                ? suggestion
                : null;
        }
        catch (COMException)
        {
            return null;
        }
        catch (InvalidCastException)
        {
            return null;
        }
        finally
        {
            ReleaseComObject(suggestions);
            ReleaseComObject(spellingError);
            ReleaseComObject(spellingErrors);
            ReleaseComObject(checker);
            ReleaseComObject(factoryObject);
        }
    }

    private static int GetEditDistance(string source, string target)
    {
        int[,] distances = new int[source.Length + 1, target.Length + 1];
        for (int i = 0; i <= source.Length; i++) distances[i, 0] = i;
        for (int j = 0; j <= target.Length; j++) distances[0, j] = j;

        for (int i = 1; i <= source.Length; i++)
        {
            for (int j = 1; j <= target.Length; j++)
            {
                int cost = char.ToLowerInvariant(source[i - 1]) ==
                    char.ToLowerInvariant(target[j - 1]) ? 0 : 1;
                distances[i, j] = Math.Min(
                    Math.Min(distances[i - 1, j] + 1, distances[i, j - 1] + 1),
                    distances[i - 1, j - 1] + cost);

                if (i > 1 && j > 1 &&
                    char.ToLowerInvariant(source[i - 1]) == char.ToLowerInvariant(target[j - 2]) &&
                    char.ToLowerInvariant(source[i - 2]) == char.ToLowerInvariant(target[j - 1]))
                {
                    distances[i, j] = Math.Min(distances[i, j], distances[i - 2, j - 2] + 1);
                }
            }
        }

        return distances[source.Length, target.Length];
    }

    private static void ReleaseComObject(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
        {
            Marshal.FinalReleaseComObject(value);
        }
    }

    [ComImport]
    [Guid("8E018A9D-2415-4677-BF08-794EA61F94BB")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpellCheckerFactory
    {
        [PreserveSig]
        int GetSupportedLanguages(out IEnumString value);

        [PreserveSig]
        int IsSupported([MarshalAs(UnmanagedType.LPWStr)] string languageTag,
            [MarshalAs(UnmanagedType.Bool)] out bool value);

        [PreserveSig]
        int CreateSpellChecker([MarshalAs(UnmanagedType.LPWStr)] string languageTag,
            out ISpellChecker value);
    }

    [ComImport]
    [Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpellChecker
    {
        [PreserveSig]
        int GetLanguageTag([MarshalAs(UnmanagedType.LPWStr)] out string value);

        [PreserveSig]
        int Check([MarshalAs(UnmanagedType.LPWStr)] string text, out IEnumSpellingError value);

        [PreserveSig]
        int Suggest([MarshalAs(UnmanagedType.LPWStr)] string word, out IEnumString value);
    }

    [ComImport]
    [Guid("803E3BD4-2828-4410-8290-418D1D73C762")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumSpellingError
    {
        [PreserveSig]
        int Next(out ISpellingError value);
    }

    [ComImport]
    [Guid("B7C82D61-FBE8-4B47-9B27-6C0D2E0DE0A3")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpellingError
    {
    }

    [ComImport]
    [Guid("00000101-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumString
    {
        [PreserveSig]
        int Next(int count,
            [MarshalAs(UnmanagedType.LPWStr)] out string value,
            out int fetchedCount);

        void Skip(int count);
        void Reset();
        void Clone(out IEnumString value);
    }
}
