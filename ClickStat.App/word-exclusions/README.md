# Word exclusions

Each language has a separate UTF-8 JSON stop-word list: `ru.json`, `en.json`, etc.
These lists contain common function words, pronouns, and adverbs that add little
value to the frequency statistics. They are not dictionaries of valid words.

The file name must match its `language` code, ignoring case. Keep `version` at 1.
Add or remove individual entries in `words`; matching ignores letter case and
surrounding whitespace. Entries are matched as whole words, not substrings.

Rules are loaded at startup and reloaded by the Words refresh action. They prevent
new stop words from being counted and hide matching existing rows without deleting
the saved history. A word excluded in one language is unaffected in another.
