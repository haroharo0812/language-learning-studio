using System.Data;
using LangStudio.Core.Data;
using LangStudio.Core.Models;
using LangStudio.Core.Text;
using Microsoft.Data.SqlClient;

namespace LangStudio.Core.Repositories;

/// <summary>語彙辞書（t_lexeme / t_sense / t_form）と取り込んだページ（t_page）の読み書き。</summary>
public sealed class DictionaryRepository
{
    private const string LexemeColumns =
        "lexeme_id, lang, lemma, lemma_key, pos_ja, reading, traditional, gloss_ja, gloss_en, etymology_ja, etymology_en, etymology_chain, " +
        "glyph_origin, origin_notes, user_note, aspect, aspect_partner, gender, sources, is_user_edited, updated_at";

    private readonly SqlDatabase _db;

    public DictionaryRepository(SqlDatabase db) => _db = db;

    // ===== 取得元 =====

    public void UpsertSources(IEnumerable<SourceInfo> sources)
    {
        foreach (var s in sources)
        {
            _db.Execute(
                """
                MERGE dbo.t_source AS t USING (SELECT @Code AS source_code) AS x ON t.source_code = x.source_code
                WHEN MATCHED THEN UPDATE SET name_ja=@NameJa, base_url=@BaseUrl, license=@License, license_url=@LicenseUrl, usage_ja=@UsageJa
                WHEN NOT MATCHED THEN INSERT (source_code, name_ja, base_url, license, license_url, usage_ja)
                    VALUES (@Code, @NameJa, @BaseUrl, @License, @LicenseUrl, @UsageJa);
                """,
                new { s.Code, s.NameJa, s.BaseUrl, s.License, s.LicenseUrl, s.UsageJa });
        }
    }

    public List<SourceInfo> GetSources() =>
        _db.Query("SELECT source_code, name_ja, base_url, license, license_url, usage_ja FROM dbo.t_source ORDER BY source_code",
            r => new SourceInfo(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5)));

    // ===== 語彙の参照 =====

    public Lexeme? FindLexeme(Lang lang, string word)
    {
        var key = TextKeys.Key(lang, word);
        var list = _db.Query($"SELECT {LexemeColumns} FROM dbo.t_lexeme WHERE lang=@Lang AND lemma_key=@Key", ReadLexeme, new { Lang = lang.Code(), Key = key });
        if (list.Count == 0 && lang == Lang.Zh)
        {
            // 繁体字で引かれたとき
            list = _db.Query($"SELECT TOP (1) {LexemeColumns} FROM dbo.t_lexeme WHERE lang='zh' AND traditional=@Key", ReadLexeme, new { Key = key });
        }

        if (list.Count == 0)
        {
            return null;
        }

        var lexeme = list[0];
        lexeme.Senses.AddRange(GetSenses(lexeme.Id));
        lexeme.FrequencyRank = _db.Scalar<int?>("SELECT rank_no FROM dbo.t_frequency WHERE lang=@Lang AND word_key=@Key", new { Lang = lang.Code(), Key = lexeme.LemmaKey });
        return lexeme;
    }

    /// <summary>解析の前にまとめて引く（語義つき）。キーは TextKeys.Key 済みのもの。</summary>
    public Dictionary<string, Lexeme> FindLexemes(Lang lang, IReadOnlyCollection<string> keys)
    {
        var result = new Dictionary<string, Lexeme>(StringComparer.Ordinal);
        if (keys.Count == 0)
        {
            return result;
        }

        using var connection = _db.OpenConnection();
        var table = KeyTable(keys);
        var lexemes = QueryWithKeys(connection,
            $"SELECT {LexemeColumns} FROM dbo.t_lexeme l WHERE l.lang=@Lang AND (l.lemma_key IN (SELECT k FROM @Keys) OR l.traditional IN (SELECT k FROM @Keys))",
            table, lang, ReadLexeme);
        foreach (var lexeme in lexemes)
        {
            result[lexeme.LemmaKey] = lexeme;
            if (!string.IsNullOrEmpty(lexeme.Traditional) && !result.ContainsKey(lexeme.Traditional))
            {
                result[lexeme.Traditional] = lexeme;
            }
        }

        if (lexemes.Count > 0)
        {
            var byId = lexemes.ToDictionary(l => l.Id);
            var senses = QueryWithKeys(connection,
                """
                SELECT s.lexeme_id, s.seq, s.pos_ja, s.gloss_lang, s.gloss, s.reading, s.example, s.example_tr, s.source_code
                FROM dbo.t_sense s JOIN dbo.t_lexeme l ON l.lexeme_id = s.lexeme_id
                WHERE l.lang=@Lang AND (l.lemma_key IN (SELECT k FROM @Keys) OR l.traditional IN (SELECT k FROM @Keys))
                ORDER BY s.lexeme_id, s.source_code, s.seq
                """,
                table, lang, r => (Id: r.GetInt32(0), Sense: ReadSense(r, 1)));
            foreach (var (id, sense) in senses)
            {
                if (byId.TryGetValue(id, out var lexeme))
                {
                    lexeme.Senses.Add(sense);
                }
            }

            var ranks = QueryWithKeys(connection,
                "SELECT word_key, rank_no FROM dbo.t_frequency WHERE lang=@Lang AND word_key IN (SELECT k FROM @Keys)",
                table, lang, r => (Key: r.GetString(0), Rank: r.GetInt32(1)));
            foreach (var (key, rank) in ranks)
            {
                if (result.TryGetValue(key, out var lexeme))
                {
                    lexeme.FrequencyRank = rank;
                }
            }
        }

        return result;
    }

    /// <summary>変化形 → 見出し語の対応をまとめて引く。</summary>
    public List<FormEntry> FindForms(Lang lang, IReadOnlyCollection<string> formKeys)
    {
        if (formKeys.Count == 0)
        {
            return [];
        }

        using var connection = _db.OpenConnection();
        return QueryWithKeys(connection,
            "SELECT form_key, lemma, pos_ja, tags, source_code FROM dbo.t_form WHERE lang=@Lang AND form_key IN (SELECT k FROM @Keys)",
            KeyTable(formKeys), lang,
            r => new FormEntry(lang, r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4)));
    }

    public List<Sense> GetSenses(int lexemeId) =>
        _db.Query("SELECT seq, pos_ja, gloss_lang, gloss, reading, example, example_tr, source_code FROM dbo.t_sense WHERE lexeme_id=@Id ORDER BY source_code, seq",
            r => ReadSense(r, 0), new { Id = lexemeId });

    public List<FormEntry> GetFormsOfLemma(Lang lang, string lemmaKey) =>
        _db.Query("SELECT form, lemma, pos_ja, tags, source_code FROM dbo.t_form WHERE lang=@Lang AND lemma_key=@Key ORDER BY form",
            r => new FormEntry(lang, r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4)),
            new { Lang = lang.Code(), Key = lemmaKey });

    /// <summary>語彙一覧（画面用）。text は見出し語・意味の部分一致。</summary>
    public List<Lexeme> Search(Lang? lang, string text, bool onlyWithJapanese, int limit)
    {
        var like = "%" + text.Trim() + "%";
        return _db.Query(
            $"""
            SELECT TOP (@Limit) {string.Join(", ", LexemeColumns.Split(", ").Select(c => "l." + c))}, f.rank_no
            FROM dbo.t_lexeme l
            LEFT JOIN dbo.t_frequency f ON f.lang = l.lang AND f.word_key = l.lemma_key
            WHERE (@Lang IS NULL OR l.lang = @Lang)
              AND (@Text = '' OR l.lemma LIKE @Like OR l.traditional LIKE @Like OR l.gloss_ja LIKE @Like OR l.gloss_en LIKE @Like)
              AND (@OnlyJa = 0 OR l.gloss_ja IS NOT NULL)
            ORDER BY CASE WHEN f.rank_no IS NULL THEN 1 ELSE 0 END, f.rank_no, LEN(l.lemma), l.lemma
            """,
            r =>
            {
                var lexeme = ReadLexeme(r);
                var ordinal = r.GetOrdinal("rank_no");
                lexeme.FrequencyRank = r.IsDBNull(ordinal) ? null : r.GetInt32(ordinal);
                return lexeme;
            },
            new { Limit = limit, Lang = lang?.Code(), Text = text.Trim(), Like = like, OnlyJa = onlyWithJapanese ? 1 : 0 });
    }

    /// <summary>中国語の分かち書きに使う語の一覧（簡体字・繁体字）。</summary>
    public List<string> GetChineseWordKeys() =>
        _db.Query("SELECT lemma_key FROM dbo.t_lexeme WHERE lang='zh' UNION SELECT traditional FROM dbo.t_lexeme WHERE lang='zh' AND traditional IS NOT NULL",
            r => r.GetString(0));

    public Dictionary<string, int> CountLexemes() =>
        _db.Query("SELECT lang, COUNT(*) FROM dbo.t_lexeme GROUP BY lang", r => (r.GetString(0), r.GetInt32(1)))
            .ToDictionary(x => x.Item1, x => x.Item2);

    public Dictionary<string, int> CountWithJapanese() =>
        _db.Query("SELECT lang, COUNT(*) FROM dbo.t_lexeme WHERE gloss_ja IS NOT NULL GROUP BY lang", r => (r.GetString(0), r.GetInt32(1)))
            .ToDictionary(x => x.Item1, x => x.Item2);

    public Dictionary<string, int> CountForms() =>
        _db.Query("SELECT lang, COUNT(*) FROM dbo.t_form GROUP BY lang", r => (r.GetString(0), r.GetInt32(1)))
            .ToDictionary(x => x.Item1, x => x.Item2);

    // ===== 語彙の保存 =====

    /// <summary>
    /// 1 語を保存する。既にあれば値を比べ、変わった項目だけを履歴に残して更新する。
    /// 利用者が手で直した語（is_user_edited）は、和訳・英語の語義を上書きしない（履歴には「手動編集を優先」と残す）。
    /// 戻り値: added / updated / unchanged。
    /// </summary>
    public string SaveLexeme(Lexeme incoming, IReadOnlyCollection<string> replaceSenseSources, string reasonJa)
    {
        incoming.LemmaKey = TextKeys.Key(incoming.Lang, incoming.Lemma);
        return _db.InTransaction((connection, transaction) =>
        {
            var existing = SqlDatabase.Query(connection, transaction,
                $"SELECT {LexemeColumns} FROM dbo.t_lexeme WITH (UPDLOCK, HOLDLOCK) WHERE lang=@Lang AND lemma_key=@Key",
                ReadLexeme, new { Lang = incoming.Lang.Code(), Key = incoming.LemmaKey }).FirstOrDefault();

            string outcome;
            int id;
            if (existing is null)
            {
                id = SqlDatabase.Scalar<int>(connection, transaction,
                    """
                    INSERT INTO dbo.t_lexeme (lang, lemma, lemma_key, pos_ja, reading, traditional, gloss_ja, gloss_en, etymology_ja, etymology_en,
                        etymology_chain, glyph_origin, origin_notes, aspect, aspect_partner, gender, sources)
                    OUTPUT INSERTED.lexeme_id
                    VALUES (@Lang, @Lemma, @Key, @Pos, @Reading, @Traditional, @GlossJa, @GlossEn, @EtymJa, @EtymEn, @Chain, @Glyph, @Notes,
                        @Aspect, @Partner, @Gender, @Sources)
                    """,
                    Params(incoming));
                outcome = "added";
            }
            else
            {
                id = existing.Id;
                var merged = Merge(existing, incoming);
                var changes = Diff(existing, merged).ToList();
                if (existing.IsUserEdited)
                {
                    foreach (var field in new[] { "gloss_ja", "gloss_en" })
                    {
                        var incomingValue = field == "gloss_ja" ? incoming.GlossJa : incoming.GlossEn;
                        var current = field == "gloss_ja" ? existing.GlossJa : existing.GlossEn;
                        if (incomingValue is not null && incomingValue != current)
                        {
                            changes.RemoveAll(c => c.Field == field);
                            AddChange(connection, transaction, "語彙", Describe(existing), field, current, incomingValue, "手動編集を優先（Web 側の変更は未反映）", incoming.Sources);
                        }
                    }

                    merged.GlossJa = existing.GlossJa;
                    merged.GlossEn = existing.GlossEn;
                }

                var sensesChanged = SensesDiffer(connection, transaction, id, incoming, replaceSenseSources);
                if (changes.Count == 0 && !sensesChanged)
                {
                    return "unchanged";
                }

                var p = Params(merged);
                SqlDatabase.Execute(connection, transaction,
                    """
                    UPDATE dbo.t_lexeme SET lemma=@Lemma, pos_ja=@Pos, reading=@Reading, traditional=@Traditional, gloss_ja=@GlossJa, gloss_en=@GlossEn,
                        etymology_ja=@EtymJa, etymology_en=@EtymEn, etymology_chain=@Chain, glyph_origin=@Glyph, origin_notes=@Notes,
                        aspect=@Aspect, aspect_partner=@Partner, gender=@Gender, sources=@Sources, updated_at=SYSDATETIME()
                    WHERE lexeme_id=@Id
                    """,
                    new { p.Lemma, p.Pos, p.Reading, p.Traditional, p.GlossJa, p.GlossEn, p.EtymJa, p.EtymEn, p.Chain, p.Glyph, p.Notes, p.Aspect, p.Partner, p.Gender, p.Sources, Id = id });

                // 新しく取れた値の追加は履歴に残さない（前の値があったものの変化だけ残す）
                foreach (var change in changes.Where(c => !string.IsNullOrEmpty(c.Old)))
                {
                    AddChange(connection, transaction, "語彙", Describe(existing), change.Field, change.Old, change.New, reasonJa, incoming.Sources);
                }

                if (sensesChanged)
                {
                    AddChange(connection, transaction, "語彙", Describe(existing), "語義", null, string.Join(" / ", incoming.Senses.Take(5).Select(s => s.Gloss)), reasonJa, incoming.Sources);
                }

                outcome = "updated";
            }

            ReplaceSenses(connection, transaction, id, incoming.Senses, replaceSenseSources);
            return outcome;
        });
    }

    /// <summary>変化形の対応を保存する（同じ変化形・同じ取得元の古い対応は消してから入れる）。</summary>
    public void SaveForms(Lang lang, string form, IReadOnlyCollection<FormEntry> entries, string sourceCode)
    {
        var formKey = TextKeys.Key(lang, form);
        _db.InTransaction((connection, transaction) =>
        {
            SqlDatabase.Execute(connection, transaction, "DELETE FROM dbo.t_form WHERE lang=@Lang AND form_key=@Key AND source_code=@Source",
                new { Lang = lang.Code(), Key = formKey, Source = sourceCode });
            foreach (var entry in entries.DistinctBy(e => (TextKeys.Key(lang, e.Lemma), e.Tags)))
            {
                SqlDatabase.Execute(connection, transaction,
                    """
                    IF NOT EXISTS (SELECT 1 FROM dbo.t_form WHERE lang=@Lang AND form_key=@Key AND lemma_key=@LemmaKey AND tags=@Tags)
                    INSERT INTO dbo.t_form (lang, form, form_key, lemma, lemma_key, pos_ja, tags, source_code)
                    VALUES (@Lang, @Form, @Key, @Lemma, @LemmaKey, @Pos, @Tags, @Source)
                    """,
                    new
                    {
                        Lang = lang.Code(), Form = form, Key = formKey, Lemma = TextKeys.StripStress(entry.Lemma), LemmaKey = TextKeys.Key(lang, entry.Lemma),
                        Pos = entry.PosJa, entry.Tags, Source = sourceCode,
                    });
            }

            return 0;
        });
    }

    /// <summary>画面からの手動編集。変わった項目を履歴に残し、is_user_edited を立てる。</summary>
    public void SaveManualEdit(int lexemeId, string? glossJa, string? glossEn, string? userNote)
    {
        _db.InTransaction((connection, transaction) =>
        {
            var existing = SqlDatabase.Query(connection, transaction, $"SELECT {LexemeColumns} FROM dbo.t_lexeme WHERE lexeme_id=@Id", ReadLexeme, new { Id = lexemeId }).Single();
            void Track(string field, string? before, string? after)
            {
                if ((before ?? "") != (after ?? ""))
                {
                    AddChange(connection, transaction, "語彙", Describe(existing), field, before, after, "手動編集", "user");
                }
            }

            Track("gloss_ja", existing.GlossJa, glossJa);
            Track("gloss_en", existing.GlossEn, glossEn);
            Track("user_note", existing.UserNote, userNote);
            SqlDatabase.Execute(connection, transaction,
                "UPDATE dbo.t_lexeme SET gloss_ja=@GlossJa, gloss_en=@GlossEn, user_note=@Note, is_user_edited=1, updated_at=SYSDATETIME() WHERE lexeme_id=@Id",
                new { GlossJa = Empty(glossJa), GlossEn = Empty(glossEn), Note = Empty(userNote), Id = lexemeId });
            return 0;
        });
    }

    // ===== ページ =====

    public (long RevisionId, string Hash, string Status)? GetPageState(string site, string title)
    {
        var rows = _db.Query("SELECT revid, content_hash, status FROM dbo.t_page WHERE site=@Site AND title=@Title",
            r => (r.GetInt64(0), r.GetString(1).Trim(), r.GetString(2)), new { Site = site, Title = title });
        return rows.Count == 0 ? null : rows[0];
    }

    public HashSet<string> GetFetchedTitles(string site, Lang lang) =>
        _db.Query("SELECT title FROM dbo.t_page WHERE site=@Site AND lang=@Lang", r => r.GetString(0), new { Site = site, Lang = lang.Code() })
            .ToHashSet(StringComparer.Ordinal);

    public List<(string Title, long RevisionId, string Status)> GetPages(string site, Lang? lang) =>
        _db.Query("SELECT title, revid, status FROM dbo.t_page WHERE site=@Site AND (@Lang IS NULL OR lang=@Lang) ORDER BY title",
            r => (r.GetString(0), r.GetInt64(1), r.GetString(2)), new { Site = site, Lang = lang?.Code() });

    public string? GetPageContent(string site, string title) =>
        _db.Scalar<string>("SELECT content FROM dbo.t_page WHERE site=@Site AND title=@Title", new { Site = site, Title = title });

    public void SavePage(WikiPage page, Lang lang)
    {
        var hash = page.Missing ? "" : TextKeys.Sha256(page.Content);
        _db.Execute(
            """
            MERGE dbo.t_page AS t USING (SELECT @Site AS site, @Title AS title) AS x ON t.site = x.site AND t.title = x.title
            WHEN MATCHED THEN UPDATE SET final_title=@Final, lang=@Lang, revid=@Rev, rev_timestamp=@Ts, content_hash=@Hash, status=@Status, content=@Content, fetched_at=SYSDATETIME()
            WHEN NOT MATCHED THEN INSERT (site, title, final_title, lang, revid, rev_timestamp, content_hash, status, content)
                VALUES (@Site, @Title, @Final, @Lang, @Rev, @Ts, @Hash, @Status, @Content);
            """,
            new
            {
                page.Site, Title = page.RequestedTitle, Final = page.Title, Lang = lang.Code(), Rev = page.RevisionId, Ts = page.Timestamp,
                Hash = hash, Status = page.Missing ? "missing" : "ok", Content = page.Missing ? null : page.Content,
            });
    }

    public Dictionary<string, int> CountPages() =>
        _db.Query("SELECT site + ' / ' + lang, COUNT(*) FROM dbo.t_page WHERE status='ok' GROUP BY site, lang", r => (r.GetString(0), r.GetInt32(1)))
            .ToDictionary(x => x.Item1, x => x.Item2);

    // ===== 頻度表 =====

    public int SaveFrequency(Lang lang, IReadOnlyList<Import.FrequencyList.Item> items)
    {
        var table = new DataTable();
        table.Columns.Add("lang", typeof(string));
        table.Columns.Add("word_key", typeof(string));
        table.Columns.Add("word", typeof(string));
        table.Columns.Add("rank_no", typeof(int));
        table.Columns.Add("occurrences", typeof(long));
        foreach (var item in items)
        {
            table.Rows.Add(lang.Code(), item.Key, item.Word, item.Rank, item.Occurrences);
        }

        using var connection = _db.OpenConnection();
        using var transaction = connection.BeginTransaction();
        SqlDatabase.Execute(connection, transaction, "DELETE FROM dbo.t_frequency WHERE lang=@Lang", new { Lang = lang.Code() });
        using (var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction) { DestinationTableName = "dbo.t_frequency" })
        {
            foreach (DataColumn column in table.Columns)
            {
                bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
            }

            bulk.WriteToServer(table);
        }

        transaction.Commit();
        return items.Count;
    }

    /// <summary>頻度順で上位 limit 語のうち、まだページを取っていない語。</summary>
    public List<string> GetTopUnfetchedWords(Lang lang, int limit, string site) =>
        _db.Query(
            """
            SELECT TOP (@Limit) f.word FROM dbo.t_frequency f
            WHERE f.lang=@Lang AND NOT EXISTS (SELECT 1 FROM dbo.t_page p WHERE p.site=@Site AND p.title=f.word_key)
              AND NOT EXISTS (SELECT 1 FROM dbo.t_page p WHERE p.site=@Site AND p.title=f.word COLLATE Latin1_General_100_BIN2)
            ORDER BY f.rank_no
            """,
            r => r.GetString(0), new { Limit = limit, Lang = lang.Code(), Site = site });

    public Dictionary<string, long> GetFrequencyCounts(Lang lang) =>
        _db.Query("SELECT word_key, occurrences FROM dbo.t_frequency WHERE lang=@Lang", r => (r.GetString(0), r.GetInt64(1)), new { Lang = lang.Code() })
            .ToDictionary(x => x.Item1, x => x.Item2, StringComparer.Ordinal);

    public int CountFrequency(Lang lang) => _db.Scalar<int>("SELECT COUNT(*) FROM dbo.t_frequency WHERE lang=@Lang", new { Lang = lang.Code() });

    // ===== CC-CEDICT の一括取り込み =====

    /// <summary>
    /// CC-CEDICT を取り込む。初回は全件を一括で入れ、2 回目以降は英語の語義・読みが変わった語だけ更新して履歴に残す。
    /// 戻り値: (追加, 更新, 変化なし)
    /// </summary>
    public (int Added, int Updated, int Unchanged) ImportCedict(IReadOnlyList<Import.CedictWord> words, string sourceCode, IProgress<string>? progress = null)
    {
        var existing = _db.Query("SELECT lemma_key, ISNULL(gloss_en,''), ISNULL(reading,''), sources, lexeme_id FROM dbo.t_lexeme WHERE lang='zh'",
            r => (Key: r.GetString(0), Gloss: r.GetString(1), Reading: r.GetString(2), Sources: r.GetString(3), Id: r.GetInt32(4)))
            .ToDictionary(x => x.Key, StringComparer.Ordinal);

        var toInsert = new List<Import.CedictWord>();
        var toUpdate = new List<(Import.CedictWord Word, int Id, string OldGloss, string OldReading, string Sources)>();
        var unchanged = 0;
        foreach (var word in words)
        {
            if (!existing.TryGetValue(word.Simplified, out var row))
            {
                toInsert.Add(word);
            }
            else if (row.Gloss != word.GlossText || (row.Sources.Contains(sourceCode, StringComparison.Ordinal) && row.Reading != word.PinyinText) || !row.Sources.Contains(sourceCode, StringComparison.Ordinal))
            {
                toUpdate.Add((word, row.Id, row.Gloss, row.Reading, row.Sources));
            }
            else
            {
                unchanged++;
            }
        }

        progress?.Report($"CC-CEDICT: 追加 {toInsert.Count:N0} 語・更新 {toUpdate.Count:N0} 語を書き込みます…");
        using var connection = _db.OpenConnection();
        using var transaction = connection.BeginTransaction();

        if (toInsert.Count > 0)
        {
            var lexemes = new DataTable();
            lexemes.Columns.Add("lang", typeof(string));
            lexemes.Columns.Add("lemma", typeof(string));
            lexemes.Columns.Add("lemma_key", typeof(string));
            lexemes.Columns.Add("pos_ja", typeof(string));
            lexemes.Columns.Add("reading", typeof(string));
            lexemes.Columns.Add("traditional", typeof(string));
            lexemes.Columns.Add("gloss_en", typeof(string));
            lexemes.Columns.Add("sources", typeof(string));
            foreach (var word in toInsert)
            {
                lexemes.Rows.Add("zh", word.Simplified, word.Simplified, CedictPos(word), TextKeys.Truncate(word.PinyinText, 300),
                    word.Traditional == word.Simplified ? null : word.Traditional, TextKeys.Truncate(word.GlossText, 2000), sourceCode);
            }

            using (var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction) { DestinationTableName = "dbo.t_lexeme", BulkCopyTimeout = 600 })
            {
                foreach (DataColumn column in lexemes.Columns)
                {
                    bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
                }

                bulk.WriteToServer(lexemes);
            }
        }

        foreach (var (word, id, oldGloss, oldReading, sources) in toUpdate)
        {
            var newSources = sources.Contains(sourceCode, StringComparison.Ordinal) ? sources : string.Join(',', new[] { sources, sourceCode }.Where(s => s.Length > 0));
            SqlDatabase.Execute(connection, transaction,
                "UPDATE dbo.t_lexeme SET gloss_en=@Gloss, reading=@Reading, traditional=@Trad, sources=@Sources, pos_ja=CASE WHEN pos_ja=N'' THEN @Pos ELSE pos_ja END, updated_at=SYSDATETIME() WHERE lexeme_id=@Id",
                new
                {
                    Gloss = TextKeys.Truncate(word.GlossText, 2000), Reading = TextKeys.Truncate(word.PinyinText, 300),
                    Trad = word.Traditional == word.Simplified ? null : word.Traditional, Sources = newSources, Pos = CedictPos(word), Id = id,
                });
            if (oldGloss.Length > 0 && oldGloss != word.GlossText && sources.Contains(sourceCode, StringComparison.Ordinal))
            {
                AddChange(connection, transaction, "語彙", "zh:" + word.Simplified, "gloss_en", oldGloss, word.GlossText, "Web 更新", sourceCode);
            }
        }

        // CC-CEDICT の語義を t_sense に入れ直す（取り込んだ語・変わった語だけ）
        var senseTable = new DataTable();
        senseTable.Columns.Add("lemma_key", typeof(string));
        senseTable.Columns.Add("seq", typeof(int));
        senseTable.Columns.Add("pos_ja", typeof(string));
        senseTable.Columns.Add("gloss", typeof(string));
        senseTable.Columns.Add("reading", typeof(string));
        foreach (var word in toInsert.Concat(toUpdate.Select(u => u.Word)))
        {
            var seq = 0;
            foreach (var reading in word.Readings)
            {
                foreach (var gloss in reading.Glosses)
                {
                    senseTable.Rows.Add(word.Simplified, ++seq, "", TextKeys.Truncate(gloss, 1000), reading.Pinyin);
                }
            }
        }

        SqlDatabase.Execute(connection, transaction, "CREATE TABLE #cedict_sense (lemma_key NVARCHAR(200) COLLATE Latin1_General_100_BIN2, seq INT, pos_ja NVARCHAR(30), gloss NVARCHAR(1000), reading NVARCHAR(100))");
        using (var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction) { DestinationTableName = "#cedict_sense", BulkCopyTimeout = 600 })
        {
            bulk.WriteToServer(senseTable);
        }

        SqlDatabase.Execute(connection, transaction,
            """
            DELETE s FROM dbo.t_sense s JOIN dbo.t_lexeme l ON l.lexeme_id = s.lexeme_id
            WHERE l.lang='zh' AND s.source_code=@Source AND l.lemma_key IN (SELECT lemma_key FROM #cedict_sense);
            INSERT INTO dbo.t_sense (lexeme_id, seq, pos_ja, gloss_lang, gloss, reading, source_code)
            SELECT l.lexeme_id, c.seq, c.pos_ja, 'en', c.gloss, c.reading, @Source
            FROM #cedict_sense c JOIN dbo.t_lexeme l ON l.lang='zh' AND l.lemma_key = c.lemma_key;
            DROP TABLE #cedict_sense;
            """,
            new { Source = sourceCode });

        transaction.Commit();
        return (toInsert.Count, toUpdate.Count, unchanged);
    }

    private static string CedictPos(Import.CedictWord word) => word.IsClassifier ? "量詞" : word.IsVerb ? "動詞" : "";

    // ===== 履歴 =====

    public List<ChangeRecord> GetChanges(int limit, string? filter) =>
        _db.Query(
            """
            SELECT TOP (@Limit) changed_at, entity_ja, entity_key, field, old_value, new_value, reason_ja, source_code
            FROM dbo.t_change WHERE (@Filter = '' OR entity_key LIKE @Like OR field LIKE @Like OR reason_ja LIKE @Like)
            ORDER BY change_id DESC
            """,
            r => new ChangeRecord(r.GetDateTime(0), r.GetString(1), r.GetString(2), r.GetString(3), SqlDatabase.S(r, "old_value"), SqlDatabase.S(r, "new_value"), r.GetString(6), r.GetString(7)),
            new { Limit = limit, Filter = filter ?? "", Like = "%" + (filter ?? "") + "%" });

    internal static void AddChange(SqlConnection connection, SqlTransaction transaction, string entity, string key, string field, string? oldValue, string? newValue, string reason, string source) =>
        SqlDatabase.Execute(connection, transaction,
            "INSERT INTO dbo.t_change (entity_ja, entity_key, field, old_value, new_value, reason_ja, source_code) VALUES (@Entity, @Key, @Field, @Old, @New, @Reason, @Source)",
            new { Entity = entity, Key = TextKeys.Truncate(key, 400), Field = field, Old = oldValue, New = newValue, Reason = reason, Source = TextKeys.Truncate(source, 30) });

    // ===== 内部 =====

    private static string Describe(Lexeme lexeme) => lexeme.Lang.Code() + ":" + lexeme.Lemma;

    private static string? Empty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static Lexeme Merge(Lexeme existing, Lexeme incoming)
    {
        // 取れなかった項目は前の値を残す。取得元の一覧は和集合
        var sources = existing.Sources.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Concat(incoming.Sources.Split(',', StringSplitOptions.RemoveEmptyEntries)).Distinct().ToList();
        var pos = existing.PosJa.Split('・', StringSplitOptions.RemoveEmptyEntries)
            .Concat(incoming.PosJa.Split('・', StringSplitOptions.RemoveEmptyEntries)).Distinct().ToList();
        return new Lexeme
        {
            Id = existing.Id,
            Lang = existing.Lang,
            Lemma = existing.Lemma,
            LemmaKey = existing.LemmaKey,
            PosJa = TextKeys.Truncate(string.Join("・", pos), 100),
            Reading = incoming.Reading ?? existing.Reading,
            Traditional = incoming.Traditional ?? existing.Traditional,
            GlossJa = incoming.GlossJa ?? existing.GlossJa,
            GlossEn = incoming.GlossEn ?? existing.GlossEn,
            EtymologyJa = incoming.EtymologyJa ?? existing.EtymologyJa,
            EtymologyEn = incoming.EtymologyEn ?? existing.EtymologyEn,
            EtymologyChain = incoming.EtymologyChain ?? existing.EtymologyChain,
            GlyphOrigin = incoming.GlyphOrigin ?? existing.GlyphOrigin,
            OriginNotes = incoming.OriginNotes ?? existing.OriginNotes,
            Aspect = incoming.Aspect ?? existing.Aspect,
            AspectPartner = incoming.AspectPartner ?? existing.AspectPartner,
            Gender = incoming.Gender ?? existing.Gender,
            Sources = TextKeys.Truncate(string.Join(',', sources), 200),
        };
    }

    private static IEnumerable<(string Field, string? Old, string? New)> Diff(Lexeme a, Lexeme b)
    {
        var pairs = new (string, string?, string?)[]
        {
            ("pos_ja", a.PosJa, b.PosJa), ("reading", a.Reading, b.Reading), ("traditional", a.Traditional, b.Traditional),
            ("gloss_ja", a.GlossJa, b.GlossJa), ("gloss_en", a.GlossEn, b.GlossEn), ("etymology_ja", a.EtymologyJa, b.EtymologyJa),
            ("etymology_en", a.EtymologyEn, b.EtymologyEn), ("etymology_chain", a.EtymologyChain, b.EtymologyChain),
            ("glyph_origin", a.GlyphOrigin, b.GlyphOrigin), ("origin_notes", a.OriginNotes, b.OriginNotes), ("aspect", a.Aspect, b.Aspect),
            ("aspect_partner", a.AspectPartner, b.AspectPartner), ("gender", a.Gender, b.Gender), ("sources", a.Sources, b.Sources),
        };
        return pairs.Where(p => (p.Item2 ?? "") != (p.Item3 ?? ""));
    }

    private static bool SensesDiffer(SqlConnection connection, SqlTransaction transaction, int id, Lexeme incoming, IReadOnlyCollection<string> sources)
    {
        if (sources.Count == 0)
        {
            return false;
        }

        var current = SqlDatabase.Query(connection, transaction,
            "SELECT source_code, seq, gloss FROM dbo.t_sense WHERE lexeme_id=@Id ORDER BY source_code, seq",
            r => (Source: r.GetString(0), Gloss: r.GetString(2)), new { Id = id })
            .Where(s => sources.Contains(s.Source)).Select(s => s.Source + "|" + s.Gloss).ToList();
        var next = incoming.Senses.Where(s => sources.Contains(s.SourceCode)).OrderBy(s => s.SourceCode, StringComparer.Ordinal).ThenBy(s => s.Seq)
            .Select(s => s.SourceCode + "|" + TextKeys.Truncate(s.Gloss, 1000)).ToList();
        return !current.SequenceEqual(next);
    }

    private static void ReplaceSenses(SqlConnection connection, SqlTransaction transaction, int id, IEnumerable<Sense> senses, IReadOnlyCollection<string> sources)
    {
        foreach (var source in sources)
        {
            SqlDatabase.Execute(connection, transaction, "DELETE FROM dbo.t_sense WHERE lexeme_id=@Id AND source_code=@Source", new { Id = id, Source = source });
        }

        foreach (var sense in senses.Where(s => sources.Contains(s.SourceCode)))
        {
            SqlDatabase.Execute(connection, transaction,
                "INSERT INTO dbo.t_sense (lexeme_id, seq, pos_ja, gloss_lang, gloss, reading, example, example_tr, source_code) VALUES (@Id, @Seq, @Pos, @GlossLang, @Gloss, @Reading, @Example, @ExampleTr, @Source)",
                new
                {
                    Id = id, sense.Seq, Pos = TextKeys.Truncate(sense.PosJa, 30), sense.GlossLang, Gloss = TextKeys.Truncate(sense.Gloss, 1000),
                    Reading = sense.Reading is null ? null : TextKeys.Truncate(sense.Reading, 100),
                    Example = sense.Example is null ? null : TextKeys.Truncate(sense.Example, 1000),
                    ExampleTr = sense.ExampleTranslation is null ? null : TextKeys.Truncate(sense.ExampleTranslation, 1000), Source = sense.SourceCode,
                });
        }
    }

    private static LexemeParams Params(Lexeme l) => new LexemeParams(
        l.Lang.Code(), l.Lemma, TextKeys.Key(l.Lang, l.Lemma), TextKeys.Truncate(l.PosJa, 100), Cut(l.Reading, 300), Cut(l.Traditional, 200),
        Cut(l.GlossJa, 1000), Cut(l.GlossEn, 2000), l.EtymologyJa, l.EtymologyEn, Cut(l.EtymologyChain, 2000), Cut(l.GlyphOrigin, 1000), l.OriginNotes,
        l.Aspect, Cut(l.AspectPartner, 300), l.Gender, TextKeys.Truncate(l.Sources, 200));

    private static string? Cut(string? text, int max) => text is null ? null : TextKeys.Truncate(text, max);

    private sealed record LexemeParams(string Lang, string Lemma, string Key, string Pos, string? Reading, string? Traditional, string? GlossJa, string? GlossEn,
        string? EtymJa, string? EtymEn, string? Chain, string? Glyph, string? Notes, string? Aspect, string? Partner, string? Gender, string Sources);

    private static Lexeme ReadLexeme(SqlDataReader r) => new()
    {
        Id = r.GetInt32(r.GetOrdinal("lexeme_id")),
        Lang = LangInfo.Parse(r.GetString(r.GetOrdinal("lang"))),
        Lemma = r.GetString(r.GetOrdinal("lemma")),
        LemmaKey = r.GetString(r.GetOrdinal("lemma_key")),
        PosJa = r.GetString(r.GetOrdinal("pos_ja")),
        Reading = SqlDatabase.S(r, "reading"),
        Traditional = SqlDatabase.S(r, "traditional"),
        GlossJa = SqlDatabase.S(r, "gloss_ja"),
        GlossEn = SqlDatabase.S(r, "gloss_en"),
        EtymologyJa = SqlDatabase.S(r, "etymology_ja"),
        EtymologyEn = SqlDatabase.S(r, "etymology_en"),
        EtymologyChain = SqlDatabase.S(r, "etymology_chain"),
        GlyphOrigin = SqlDatabase.S(r, "glyph_origin"),
        OriginNotes = SqlDatabase.S(r, "origin_notes"),
        UserNote = SqlDatabase.S(r, "user_note"),
        Aspect = SqlDatabase.S(r, "aspect"),
        AspectPartner = SqlDatabase.S(r, "aspect_partner"),
        Gender = SqlDatabase.S(r, "gender"),
        Sources = r.GetString(r.GetOrdinal("sources")),
        IsUserEdited = SqlDatabase.B(r, "is_user_edited"),
        UpdatedAt = r.GetDateTime(r.GetOrdinal("updated_at")),
    };

    private static Sense ReadSense(SqlDataReader r, int offset) => new()
    {
        Seq = r.GetInt32(offset),
        PosJa = r.GetString(offset + 1),
        GlossLang = r.GetString(offset + 2),
        Gloss = r.GetString(offset + 3),
        Reading = r.IsDBNull(offset + 4) ? null : r.GetString(offset + 4),
        Example = r.IsDBNull(offset + 5) ? null : r.GetString(offset + 5),
        ExampleTranslation = r.IsDBNull(offset + 6) ? null : r.GetString(offset + 6),
        SourceCode = r.GetString(offset + 7),
    };

    // キーの一覧はテーブル値パラメーターの代わりに一時表で渡す（型を DB に作らずに済む）
    private static DataTable KeyTable(IEnumerable<string> keys)
    {
        var table = new DataTable();
        table.Columns.Add("k", typeof(string));
        foreach (var key in keys.Where(k => !string.IsNullOrEmpty(k)).Distinct(StringComparer.Ordinal))
        {
            table.Rows.Add(TextKeys.Truncate(key, 200));
        }

        return table;
    }

    private static List<T> QueryWithKeys<T>(SqlConnection connection, string sql, DataTable keys, Lang lang, Func<SqlDataReader, T> map)
    {
        SqlDatabase.Execute(connection, null, "IF OBJECT_ID('tempdb..#keys') IS NOT NULL DROP TABLE #keys; CREATE TABLE #keys (k NVARCHAR(200) COLLATE Latin1_General_100_BIN2 PRIMARY KEY)");
        // 既定の 30 秒だと、メモリが逼迫して SQL Server が遅いときに打ち切られる（ローカル LLM と同時に動かしたときに実際に起きた）
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "#keys", BulkCopyTimeout = 300 })
        {
            bulk.WriteToServer(keys);
        }

        var replaced = sql.Replace("@Keys", "#keys", StringComparison.Ordinal);
        return SqlDatabase.Query(connection, null, replaced, map, new { Lang = lang.Code() });
    }
}
