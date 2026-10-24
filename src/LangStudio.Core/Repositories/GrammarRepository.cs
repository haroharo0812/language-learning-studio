using LangStudio.Core.Data;
using LangStudio.Core.Models;
using LangStudio.Core.Text;
using Microsoft.Data.SqlClient;

namespace LangStudio.Core.Repositories;

/// <summary>文法辞書（t_grammar）と、その Web 参照（t_grammar_ref）の読み書き。</summary>
public sealed class GrammarRepository
{
    private const string Columns =
        "grammar_id, code, lang, name_ja, category_ja, level_ja, pattern, ja_markers, summary_ja, explanation_ja, origin_ja, translation_tip_ja, " +
        "example, example_ja, is_builtin, is_user_edited, catalog_version, updated_at";

    private readonly SqlDatabase _db;

    public GrammarRepository(SqlDatabase db) => _db = db;

    public List<GrammarItem> GetAll(Lang? lang = null)
    {
        var items = _db.Query($"SELECT {Columns} FROM dbo.t_grammar WHERE (@Lang IS NULL OR lang=@Lang) ORDER BY lang, grammar_id", Read, new { Lang = lang?.Code() });
        var refs = GetReferences(null).ToLookup(r => r.GrammarCode, StringComparer.Ordinal);
        foreach (var item in items)
        {
            item.References.AddRange(refs[item.Code]);
        }

        return items;
    }

    public GrammarItem? Find(string code)
    {
        var item = _db.Query($"SELECT {Columns} FROM dbo.t_grammar WHERE code=@Code", Read, new { Code = code }).FirstOrDefault();
        item?.References.AddRange(GetReferences(code));
        return item;
    }

    public List<GrammarReference> GetReferences(string? code) =>
        _db.Query(
            "SELECT ref_id, grammar_code, site, title, section, url, excerpt, revid, content_hash, status, fetched_at FROM dbo.t_grammar_ref WHERE (@Code IS NULL OR grammar_code=@Code) ORDER BY ref_id",
            r => new GrammarReference
            {
                Id = r.GetInt32(0),
                GrammarCode = r.GetString(1),
                Site = r.GetString(2),
                Title = r.GetString(3),
                Section = r.GetString(4),
                Url = r.GetString(5),
                Excerpt = SqlDatabase.S(r, "excerpt"),
                RevisionId = r.GetInt64(7),
                ContentHash = r.GetString(8).Trim(),
                Status = r.GetString(9),
                FetchedAt = SqlDatabase.D(r, "fetched_at"),
            },
            new { Code = code });

    /// <summary>
    /// 同梱カタログを入れる。新しい項目は追加、版が上がった項目は「利用者が直していなければ」更新する。
    /// 参照（t_grammar_ref）は無いものだけ足す（取得済みの抜粋は消さない）。戻り値: (追加, 更新)。
    /// </summary>
    public (int Added, int Updated) SeedCatalog(IEnumerable<GrammarItem> catalog)
    {
        var added = 0;
        var updated = 0;
        _db.InTransaction((connection, transaction) =>
        {
            var existing = SqlDatabase.Query(connection, transaction, "SELECT code, catalog_version, is_user_edited FROM dbo.t_grammar",
                r => (Code: r.GetString(0), Version: r.GetInt32(1), Edited: r.GetBoolean(2))).ToDictionary(x => x.Code, StringComparer.Ordinal);
            foreach (var item in catalog)
            {
                if (!existing.TryGetValue(item.Code, out var row))
                {
                    Insert(connection, transaction, item);
                    added++;
                }
                else if (row.Version < item.CatalogVersion && !row.Edited)
                {
                    Update(connection, transaction, item, "同梱カタログの更新", isUserEdit: false);
                    updated++;
                }

                foreach (var reference in item.References)
                {
                    SqlDatabase.Execute(connection, transaction,
                        """
                        IF NOT EXISTS (SELECT 1 FROM dbo.t_grammar_ref WHERE grammar_code=@Code AND site=@Site AND title=@Title AND section=@Section)
                        INSERT INTO dbo.t_grammar_ref (grammar_code, site, title, section, url) VALUES (@Code, @Site, @Title, @Section, @Url)
                        """,
                        new { item.Code, reference.Site, reference.Title, reference.Section, reference.Url });
                }
            }

            return 0;
        });
        return (added, updated);
    }

    /// <summary>画面からの編集（新規も含む）。変わった項目を履歴に残す。</summary>
    public void SaveEdit(GrammarItem item)
    {
        _db.InTransaction((connection, transaction) =>
        {
            var exists = SqlDatabase.Scalar<int>(connection, transaction, "SELECT COUNT(*) FROM dbo.t_grammar WHERE code=@Code", new { item.Code }) > 0;
            if (exists)
            {
                Update(connection, transaction, item, "手動編集", isUserEdit: true);
            }
            else
            {
                item.IsBuiltIn = false;
                Insert(connection, transaction, item);
                DictionaryRepository.AddChange(connection, transaction, "文法", item.Code, "新規", null, item.NameJa, "手動編集", "user");
            }

            return 0;
        });
    }

    public void Delete(string code)
    {
        _db.InTransaction((connection, transaction) =>
        {
            SqlDatabase.Execute(connection, transaction, "DELETE FROM dbo.t_grammar_ref WHERE grammar_code=@Code; DELETE FROM dbo.t_grammar WHERE code=@Code AND is_builtin=0", new { Code = code });
            DictionaryRepository.AddChange(connection, transaction, "文法", code, "削除", null, null, "手動編集", "user");
            return 0;
        });
    }

    /// <summary>Web 参照の取得結果を保存する。抜粋が変わっていれば履歴に残す。戻り値: added / updated / unchanged / failed。</summary>
    public string SaveReferenceFetch(GrammarReference reference, string? excerpt, long revisionId, string status)
    {
        var hash = excerpt is null ? "" : TextKeys.Sha256(excerpt);
        return _db.InTransaction((connection, transaction) =>
        {
            var current = SqlDatabase.Query(connection, transaction, "SELECT content_hash, excerpt, status FROM dbo.t_grammar_ref WHERE ref_id=@Id",
                r => (Hash: r.GetString(0).Trim(), Excerpt: SqlDatabase.S(r, "excerpt"), Status: r.GetString(2)), new { reference.Id }).Single();
            if (status != "ok")
            {
                SqlDatabase.Execute(connection, transaction, "UPDATE dbo.t_grammar_ref SET status=@Status, fetched_at=SYSDATETIME() WHERE ref_id=@Id", new { Status = status, reference.Id });
                return "failed";
            }

            if (current.Hash == hash)
            {
                SqlDatabase.Execute(connection, transaction, "UPDATE dbo.t_grammar_ref SET revid=@Rev, status='ok', fetched_at=SYSDATETIME() WHERE ref_id=@Id", new { Rev = revisionId, reference.Id });
                return "unchanged";
            }

            SqlDatabase.Execute(connection, transaction,
                "UPDATE dbo.t_grammar_ref SET excerpt=@Excerpt, revid=@Rev, content_hash=@Hash, status='ok', fetched_at=SYSDATETIME() WHERE ref_id=@Id",
                new { Excerpt = excerpt, Rev = revisionId, Hash = hash, reference.Id });
            if (!string.IsNullOrEmpty(current.Hash))
            {
                DictionaryRepository.AddChange(connection, transaction, "文法の Web 参照", reference.GrammarCode + " / " + reference.Title + (reference.Section.Length > 0 ? "#" + reference.Section : ""),
                    "excerpt", current.Excerpt, excerpt, "Web 更新", reference.Site);
                return "updated";
            }

            return "added";
        });
    }

    public int Count() => _db.Scalar<int>("SELECT COUNT(*) FROM dbo.t_grammar");

    public int CountFetchedReferences() => _db.Scalar<int>("SELECT COUNT(*) FROM dbo.t_grammar_ref WHERE status='ok'");

    public int CountReferences() => _db.Scalar<int>("SELECT COUNT(*) FROM dbo.t_grammar_ref");

    private static void Insert(SqlConnection connection, SqlTransaction transaction, GrammarItem item) =>
        SqlDatabase.Execute(connection, transaction,
            """
            INSERT INTO dbo.t_grammar (code, lang, name_ja, category_ja, level_ja, pattern, ja_markers, summary_ja, explanation_ja, origin_ja,
                translation_tip_ja, example, example_ja, is_builtin, is_user_edited, catalog_version)
            VALUES (@Code, @Lang, @NameJa, @CategoryJa, @LevelJa, @Pattern, @JaMarkers, @SummaryJa, @ExplanationJa, @OriginJa, @TipJa,
                @Example, @ExampleJa, @Builtin, 0, @CatalogVersion)
            """,
            Params(item));

    private static void Update(SqlConnection connection, SqlTransaction transaction, GrammarItem item, string reason, bool isUserEdit)
    {
        var before = SqlDatabase.Query(connection, transaction, $"SELECT {Columns} FROM dbo.t_grammar WHERE code=@Code", Read, new { item.Code }).Single();
        var pairs = new (string Field, string Old, string New)[]
        {
            ("name_ja", before.NameJa, item.NameJa), ("pattern", before.Pattern, item.Pattern), ("ja_markers", before.JaMarkers, item.JaMarkers),
            ("summary_ja", before.SummaryJa, item.SummaryJa), ("explanation_ja", before.ExplanationJa, item.ExplanationJa),
            ("origin_ja", before.OriginJa, item.OriginJa), ("translation_tip_ja", before.TranslationTipJa, item.TranslationTipJa),
            ("example", before.Example, item.Example), ("example_ja", before.ExampleJa, item.ExampleJa),
        };
        foreach (var (field, old, @new) in pairs.Where(p => p.Old != p.New))
        {
            DictionaryRepository.AddChange(connection, transaction, "文法", item.Code, field, old, @new, reason, isUserEdit ? "user" : "builtin");
        }

        var p = Params(item);
        SqlDatabase.Execute(connection, transaction,
            """
            UPDATE dbo.t_grammar SET name_ja=@NameJa, category_ja=@CategoryJa, level_ja=@LevelJa, pattern=@Pattern, ja_markers=@JaMarkers,
                summary_ja=@SummaryJa, explanation_ja=@ExplanationJa, origin_ja=@OriginJa, translation_tip_ja=@TipJa, example=@Example,
                example_ja=@ExampleJa, catalog_version=CASE WHEN @IsUser=1 THEN catalog_version ELSE @CatalogVersion END,
                is_user_edited=CASE WHEN @IsUser=1 THEN 1 ELSE is_user_edited END, updated_at=SYSDATETIME()
            WHERE code=@Code
            """,
            new
            {
                p.Code, p.NameJa, p.CategoryJa, p.LevelJa, p.Pattern, p.JaMarkers, p.SummaryJa, p.ExplanationJa, p.OriginJa, p.TipJa,
                p.Example, p.ExampleJa, p.CatalogVersion, IsUser = isUserEdit ? 1 : 0,
            });
    }

    private static GrammarParams Params(GrammarItem i) => new(
        i.Code, i.Lang.Code(), i.NameJa, i.CategoryJa, i.LevelJa, i.Pattern, i.JaMarkers, i.SummaryJa, i.ExplanationJa, i.OriginJa,
        i.TranslationTipJa, i.Example, i.ExampleJa, i.IsBuiltIn ? 1 : 0, i.CatalogVersion);

    private sealed record GrammarParams(string Code, string Lang, string NameJa, string CategoryJa, string LevelJa, string Pattern, string JaMarkers,
        string SummaryJa, string ExplanationJa, string OriginJa, string TipJa, string Example, string ExampleJa, int Builtin, int CatalogVersion);

    private static GrammarItem Read(SqlDataReader r) => new()
    {
        Id = r.GetInt32(0),
        Code = r.GetString(1),
        Lang = LangInfo.Parse(r.GetString(2)),
        NameJa = r.GetString(3),
        CategoryJa = r.GetString(4),
        LevelJa = r.GetString(5),
        Pattern = r.GetString(6),
        JaMarkers = r.GetString(7),
        SummaryJa = r.GetString(8),
        ExplanationJa = r.GetString(9),
        OriginJa = r.GetString(10),
        TranslationTipJa = r.GetString(11),
        Example = r.GetString(12),
        ExampleJa = r.GetString(13),
        IsBuiltIn = r.GetBoolean(14),
        IsUserEdited = r.GetBoolean(15),
        CatalogVersion = r.GetInt32(16),
        UpdatedAt = r.GetDateTime(17),
    };
}
