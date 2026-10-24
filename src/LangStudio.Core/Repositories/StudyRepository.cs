using LangStudio.Core.Data;
using LangStudio.Core.Models;
using LangStudio.Core.Text;

namespace LangStudio.Core.Repositories;

/// <summary>読み込んだ対訳ファイル（t_study_file / t_study_pair）と、その解説の保存。</summary>
public sealed class StudyRepository
{
    private readonly SqlDatabase _db;

    public StudyRepository(SqlDatabase db) => _db = db;

    public sealed record StudyFile(int Id, string Path, string FileName, string FormatJa, int PairCount, DateTime ImportedAt);

    /// <summary>ファイルを登録する。同じパス・同じ中身が登録済みなら、その ID を返す（解説を残すため）。</summary>
    public int SaveFile(string path, string fileHash, string formatJa, IReadOnlyList<StudyPair> pairs)
    {
        var existing = _db.Scalar<int?>("SELECT TOP (1) file_id FROM dbo.t_study_file WHERE path=@Path AND file_hash=@Hash ORDER BY file_id DESC", new { Path = path, Hash = fileHash });
        if (existing is not null)
        {
            return existing.Value;
        }

        return _db.InTransaction((connection, transaction) =>
        {
            var id = SqlDatabase.Scalar<int>(connection, transaction,
                "INSERT INTO dbo.t_study_file (path, file_name, file_hash, format_ja, pair_count) OUTPUT INSERTED.file_id VALUES (@Path, @Name, @Hash, @Format, @Count)",
                new { Path = TextKeys.Truncate(path, 500), Name = TextKeys.Truncate(System.IO.Path.GetFileName(path), 260), Hash = fileHash, Format = formatJa, Count = pairs.Count });
            foreach (var pair in pairs)
            {
                SqlDatabase.Execute(connection, transaction,
                    "INSERT INTO dbo.t_study_pair (file_id, seq, line_no, lang, source_text, japanese_text) VALUES (@Id, @Seq, @LineNo, @Lang, @Source, @Japanese)",
                    new { Id = id, pair.Seq, pair.LineNo, Lang = pair.Lang.Code(), Source = TextKeys.Truncate(pair.SourceText, 2000), Japanese = TextKeys.Truncate(pair.JapaneseText, 2000) });
            }

            return id;
        });
    }

    public List<StudyFile> GetFiles() =>
        _db.Query("SELECT file_id, path, file_name, format_ja, pair_count, imported_at FROM dbo.t_study_file ORDER BY file_id DESC",
            r => new StudyFile(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4), r.GetDateTime(5)));

    public List<StudyPair> GetPairs(int fileId) =>
        _db.Query("SELECT pair_id, seq, line_no, lang, source_text, japanese_text, explanation FROM dbo.t_study_pair WHERE file_id=@Id ORDER BY seq",
            r => new StudyPair
            {
                Id = r.GetInt32(0),
                Seq = r.GetInt32(1),
                LineNo = r.GetInt32(2),
                Lang = LangInfo.Parse(r.GetString(3)),
                SourceText = r.GetString(4),
                JapaneseText = r.GetString(5),
                Explanation = SqlDatabase.S(r, "explanation"),
            },
            new { Id = fileId });

    public void SaveExplanation(int pairId, string explanation) =>
        _db.Execute("UPDATE dbo.t_study_pair SET explanation=@Text, analyzed_at=SYSDATETIME() WHERE pair_id=@Id", new { Text = explanation, Id = pairId });

    public int CountPairs() => _db.Scalar<int>("SELECT COUNT(*) FROM dbo.t_study_pair");
}
