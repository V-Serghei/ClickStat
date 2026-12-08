using System.IO;
using System.Text.Json;
using ClickStat.Infrastructure.Data.Model;

namespace ClickStat.Infrastructure.Data.Words;

public sealed class WordExclusions
{
    private readonly HashSet<string> _words;

    public string LanguageCode { get; }

    private WordExclusions(WordExclusionFile settings)
    {
        LanguageCode = InputLanguageCode.Normalize(settings.Language);
        _words = CreateSet(settings.Words);
    }

    public static WordExclusions Load(string filePath)
    {
        string json = File.ReadAllText(filePath);
        string expectedLanguage =
            Path.GetFileNameWithoutExtension(filePath);

        return FromJson(json, expectedLanguage);
    }

    public static WordExclusions FromJson(
        string json,
        string expectedLanguage)
    {
        var settings = JsonSerializer.Deserialize<WordExclusionFile>(
            json,
            new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

        if (settings is null)
            throw new InvalidDataException("The exclusions file is empty.");

        if (settings.Version != 1)
            throw new InvalidDataException(
                $"Unknown format version: {settings.Version}.");

        string code = InputLanguageCode.Normalize(settings.Language);

        if (!string.Equals(
                settings.Language, code,
                StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(
                code, expectedLanguage,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                "The language inside the file does not match the file name.");
        }
        if (settings.Words is null)
        {
            throw new InvalidDataException(
                "The words list must be an array.");
        }
        return new WordExclusions(settings);
    }

    public bool IsWordExcluded(string word)
    {
        return _words.Contains(word.Trim());
    }

    public string[] GetWords() => _words.ToArray();

    private static HashSet<string> CreateSet(string[] values)
    {
        return new HashSet<string>(
            values
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim()),
            StringComparer.OrdinalIgnoreCase);
    }
}
