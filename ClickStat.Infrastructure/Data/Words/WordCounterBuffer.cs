using ClickStat.Infrastructure.Data.Abstractions;
using ClickStat.Infrastructure.Data.Model;

namespace ClickStat.Infrastructure.Data.Words;

internal sealed class WordCounterBuffer : IWordCounterBuffer
{
    private readonly Dictionary<CapturedWord, int> _counts = new();

    public void Add(CapturedWord word)
    {
        _counts[word] = _counts.GetValueOrDefault(word) + 1;
    }

    public Dictionary<CapturedWord, int> Take()
    {
        var batch = new Dictionary<CapturedWord, int>(_counts);

        _counts.Clear();

        return batch;
    }

    public void Restore(IReadOnlyDictionary<CapturedWord, int> batch)
    {
        foreach (var (word, count) in batch)
        {
            _counts[word] = _counts.GetValueOrDefault(word) + count;
        }
    }

    public void Clear()
    {
        _counts.Clear();
    }
}
