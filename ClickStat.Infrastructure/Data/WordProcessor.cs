using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using ClickStat.Infrastructure.Data.Context;
using ClickStat.Infrastructure.Data.Model;
using ClickStat.Infrastructure.Data.Repositories;
using ClickStat.Infrastructure.Diagnostics;
using ClickStat.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Timer = System.Timers.Timer;
using ClickStat.Infrastructure.Data.Words;

namespace ClickStat.Infrastructure.Data;

/// <summary>
/// Reconstructs words from key events and tracks their frequencies.
/// Flushes buffered counts to the database every 30 seconds.
/// </summary>
public sealed class WordProcessor : IDisposable
{
    private const int FlushIntervalSeconds = 30;
    private const int MinWordLength        = 2;
    private const int MaxWordLength        = 120;
    private const int VisibleMinimumCount  = 6;
    private readonly WordExclusionCatalog _exclusions;
    private readonly bool _autoFlushEnabled;
    private readonly string _dbPath;
    private readonly string _captureSettingPath;
    private readonly Timer  _timer;
    private readonly object _lock = new();
    private readonly SemaphoreSlim _flushGate = new(1, 1);

    // In-memory buffers
    private readonly StringBuilder              _buffer   = new();
    private string _currentWordLanguageCode = "UND";
    private readonly Dictionary<CapturedWord, int> _words = new();
    private volatile bool _captureEnabled;
    private readonly IWordStatisticsRepository _repository;
    
    public WordProcessor()
        : this(
            Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.MyDocuments),
                "KeyClick"),
            Path.Combine(AppContext.BaseDirectory, "word-exclusions")) { }
    
    internal WordProcessor(
        string dataDirectory,
        string exclusionsDirectory,
        bool autoFlushEnabled = true,
        IWordStatisticsRepository? repository = null)
    {
        Directory.CreateDirectory(dataDirectory);

        _dbPath = Path.Combine(dataDirectory, "key_statistics.db");
        _repository = repository ?? new SqliteWordStatisticsRepository(_dbPath);
        _captureSettingPath = Path.Combine(dataDirectory, "word-capture.txt");
        _exclusions = new WordExclusionCatalog(exclusionsDirectory);
        _autoFlushEnabled = autoFlushEnabled;

        try
        {
            _captureEnabled =
                !File.Exists(_captureSettingPath) ||
                File.ReadAllText(_captureSettingPath).Trim() != "0";
        }
        catch (IOException)
        {
            _captureEnabled = true;
        }
        catch (UnauthorizedAccessException)
        {
            _captureEnabled = true;
        }

        ReloadExclusions();

        _timer = new Timer(FlushIntervalSeconds * 1000)
        {
            AutoReset = true
        };

        _timer.Elapsed += async (_, _) => await Flush();

        if (_captureEnabled && _autoFlushEnabled)
            _timer.Start();
    }
    
    public string? ReloadExclusions()
    {
        var error = _exclusions.Reload();

        if (error != null)
            PerformanceLog.Record("error", "words.exclusions.load");

        return error;
    }
    /// <summary>Controls word collection.</summary>
    public bool CaptureEnabled
    {
        get => _captureEnabled;
        set
        {
            lock (_lock)
            {
                if (_captureEnabled == value) return;
                _captureEnabled = value;
                _buffer.Clear();
                if (!value)
                {
                    _words.Clear();
                    _timer.Stop();
                }
                else if (_autoFlushEnabled)
                    _timer.Start();
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_captureSettingPath)!);
                File.WriteAllText(_captureSettingPath, value ? "1" : "0");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    // ── Public API ────────────────────────────────────────────────────────

    /// <summary>
    /// Call from MainViewModel.OnKeyDownReceived when no Ctrl/Alt held.
    /// Uses ToUnicode to get the actual character for ANY keyboard layout (RU, EN, DE, …).
    /// </summary>
    public void ProcessKey(Keys key, bool shift = false)
    {
        if (!_captureEnabled) return;
        lock (_lock)
        {
            if (!_captureEnabled) return;
            if (key == Keys.Back)
            {
                if (_buffer.Length > 0) _buffer.Remove(_buffer.Length - 1, 1);
                return;
            }

            // Try to resolve the actual unicode character for current layout + modifier state
            char? ch = ResolveChar(key, shift);

            if (ch.HasValue && char.IsLetter(ch.Value))
            {
                if (_buffer.Length == 0)
                {
                    var layout = LayoutService.GetCurrent();
                    _currentWordLanguageCode = InputLanguageCode.Normalize(layout.Code);
                }
                
                if (_buffer.Length <= MaxWordLength)
                    _buffer.Append(char.ToLowerInvariant(ch.Value));

                return;
            }

            // Word boundary: space, punctuation, enter, tab, etc.
            if (IsWordBoundary(key) || (ch.HasValue && (char.IsWhiteSpace(ch.Value) || char.IsPunctuation(ch.Value))))
                CompleteWord();

        }
    }

    /// <summary>
    /// Converts a virtual key to the character produced in the current keyboard layout.
    /// Uses flag 4 (peek-only) to avoid consuming dead key state.
    /// </summary>
    private static char? ResolveChar(Keys key, bool shift)
    {
        var keyState = new byte[256];
        var keyCode = key & Keys.KeyCode;
        int virtualKey = (int)keyCode;
        if (virtualKey is <= 0 or > 255) return null;

        keyState[virtualKey] = 0x80;
        if ((GetKeyState((int)Keys.Capital) & 0x0001) != 0)
            keyState[(int)Keys.Capital] = 0x01;

        if (shift)
        {
            keyState[(int)Keys.ShiftKey] = 0x80;
            keyState[(int)Keys.LShiftKey] = 0x80;
        }

        var sb = new StringBuilder(4);
        var layout = LayoutService.GetCurrentKeyboardLayoutHandle();
        var scanCode = MapVirtualKeyEx((uint)virtualKey, 0, layout);
        var result = ToUnicodeEx((uint)virtualKey, scanCode, keyState, sb, 4, 4, layout);
        if (result > 0 && sb.Length > 0)
            return sb[0];
        return null;
    }

    [DllImport("user32.dll")]
    private static extern int ToUnicodeEx(
        uint wVirtKey,
        uint wScanCode,
        byte[] lpKeyState,
        [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pwszBuff,
        int cchBuff,
        uint wFlags,
        IntPtr dwhkl);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyEx(uint uCode, uint uMapType, IntPtr dwhkl);

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int nVirtKey);

    public void ClearBuffer()
    {
        if (!_captureEnabled) return;
        lock (_lock)
        {
            _buffer.Clear(); 
        }
    }

    // ── DB data access ────────────────────────────────────────────────────

    public async Task<List<WordStatistics>> GetTopWords(int limit = 50)
    {
        var result = new List<WordStatistics>();

        if (limit <= 0)
            return result;

        
        await foreach (var word in _repository.ReadWordAsync(VisibleMinimumCount))
        {
            if (_exclusions.IsWordExcluded(word.Word, word.LanguageCode))
                continue;

            result.Add(word);

            if (result.Count >= limit)
                break;
        }
        return result;
    }

    // ── Internal ──────────────────────────────────────────────────────────
    private static bool IsAcceptableWord(string? raw)
    {
        return WordCandidateFilter.IsWordCandidate(raw);
    }

    private static bool IsRecognizedWord(string word)
    {
        return EnglishDictionary.Contains(word);
    }

    private void CompleteWord()
    {
        if (_buffer.Length < MinWordLength)
        {
            _buffer.Clear();
            return;
        }

        var capturedWord = CapturedWord.Create(
            _buffer.ToString(),
            _currentWordLanguageCode);

        _buffer.Clear();

        RecordWord(capturedWord);
    }

    internal void RecordWord(CapturedWord word)
    {
        lock (_lock)
        {
            if (!_captureEnabled)
                return;

            if (!WordCandidateFilter.IsWordCandidate(word.Text))
                return;

            if (!_exclusions.IsWordExcluded(
                    word.Text, word.LanguageCode))
            {
                _words[word] = _words.GetValueOrDefault(word) + 1;
            }

            PerformanceLog.CountWord();
        }
    }

    public Task FlushAsync() => Flush();

    private async Task Flush()
    {
        using var timing = PerformanceLog.Measure("words.flush");
        await _flushGate.WaitAsync();
        try
        {
            await FlushCore();
        }
        finally
        {
            _flushGate.Release();
        }
    }

    private async Task FlushCore()
    {
        Dictionary<CapturedWord, int> wordSnap;
        lock (_lock)
        {
            if (!_captureEnabled) return;
            if (_words.Count == 0 ) return;
            wordSnap = new Dictionary<CapturedWord, int>(_words);
            _words.Clear(); 
        }

        try
        {
            await _repository.SaveBatchAsync(wordSnap);
        }
        catch (Exception ex)
        {
            // Disposing an uncommitted transaction rolls it back before recovery.
            PerformanceLog.Record("error", "words.flush." + ex.GetType().Name);
            // Restore data on failure
            lock (_lock)
            {
                if (_captureEnabled)
                {
                    foreach (var (k, v) in wordSnap)   _words[k]   = _words.GetValueOrDefault(k)   + v;
                }
            }
        }
    }

    public async Task AnalyzeHistoryAsync()
    {
        using var timing = PerformanceLog.Measure("words.analyze");
        await _flushGate.WaitAsync();
        try
        {
            await Task.Run(() =>
            {
                CleanInvalidHistory();
            });
        }
        finally { _flushGate.Release(); }
    }

    public async Task DeleteHistoryAsync()
    {
        using var timing = PerformanceLog.Measure("words.delete");
        await _flushGate.WaitAsync();
        try
        {
            if (_captureEnabled) throw new InvalidOperationException("Disable word collection before deleting history.");
            await _repository.DeleteHistoryAsync();
        }
        finally { _flushGate.Release(); }
    }

    private void CleanInvalidHistory()
    {
        using var ctx = new DataContext(_dbPath);

        var words = ctx.WordStatistics.ToList();
        var invalidWords = words.Where(w => !IsAcceptableWord(w.Word)).ToList();
        if (invalidWords.Count > 0)
            ctx.WordStatistics.RemoveRange(invalidWords);

        foreach (var word in words.Except(invalidWords))
        {
            bool isKnown = IsRecognizedWord(word.Word);
            if (word.IsKnown != isKnown)
                word.IsKnown = isKnown;
        }

        if (invalidWords.Count > 0  || ctx.ChangeTracker.HasChanges())
            ctx.SaveChanges();
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private static bool IsWordBoundary(Keys key) => key is
        Keys.Space or Keys.Enter or Keys.Return or Keys.Tab or
        Keys.OemPeriod or Keys.Oemcomma or Keys.OemSemicolon or
        Keys.OemQuestion or Keys.Oem2 or Keys.OemQuotes or
        Keys.Escape or Keys.Delete or Keys.Next or Keys.Prior;

    public async Task OnApplicationExitAsync()
    {
        _timer.Stop();
        await Flush();
    }

    public void Dispose()
    {
        _timer.Stop();
        _timer.Dispose();
    }
}
