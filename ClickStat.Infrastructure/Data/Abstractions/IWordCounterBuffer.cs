using ClickStat.Infrastructure.Data.Model;

namespace ClickStat.Infrastructure.Data.Abstractions;

internal interface IWordCounterBuffer
{
    void Add(CapturedWord word);

    Dictionary<CapturedWord, int> Take();

    void Restore(IReadOnlyDictionary<CapturedWord, int> batch);

    void Clear();
}
