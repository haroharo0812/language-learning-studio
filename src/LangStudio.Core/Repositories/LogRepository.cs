using LangStudio.Core.Data;
using LangStudio.Core.Models;

namespace LangStudio.Core.Repositories;

/// <summary>取得の記録（t_fetch_log）と設定（t_setting）。</summary>
public sealed class LogRepository
{
    private readonly SqlDatabase _db;

    public LogRepository(SqlDatabase db) => _db = db;

    public int Start(string kindJa, string target) =>
        _db.Scalar<int>("INSERT INTO dbo.t_fetch_log (started_at, kind_ja, target) OUTPUT INSERTED.log_id VALUES (SYSDATETIME(), @Kind, @Target)",
            new { Kind = kindJa, Target = Text.TextKeys.Truncate(target, 400) });

    public void Finish(int id, int added, int updated, int unchanged, int failed, string resultJa, string? message) =>
        _db.Execute(
            "UPDATE dbo.t_fetch_log SET finished_at=SYSDATETIME(), added=@Added, updated=@Updated, unchanged=@Unchanged, failed=@Failed, result_ja=@Result, message=@Message WHERE log_id=@Id",
            new { Id = id, Added = added, Updated = updated, Unchanged = unchanged, Failed = failed, Result = resultJa, Message = message });

    public List<FetchLog> Recent(int limit) =>
        _db.Query(
            "SELECT TOP (@Limit) log_id, started_at, finished_at, kind_ja, target, added, updated, unchanged, failed, result_ja, message FROM dbo.t_fetch_log ORDER BY log_id DESC",
            r => new FetchLog
            {
                Id = r.GetInt32(0),
                StartedAt = r.GetDateTime(1),
                FinishedAt = SqlDatabase.D(r, "finished_at"),
                KindJa = r.GetString(3),
                Target = r.GetString(4),
                Added = r.GetInt32(5),
                Updated = r.GetInt32(6),
                Unchanged = r.GetInt32(7),
                Failed = r.GetInt32(8),
                ResultJa = r.GetString(9),
                Message = SqlDatabase.S(r, "message"),
            },
            new { Limit = limit });

    public string? GetSetting(string key) => _db.Scalar<string>("SELECT setting_value FROM dbo.t_setting WHERE setting_key=@Key", new { Key = key });

    public void SetSetting(string key, string value) =>
        _db.Execute(
            """
            MERGE dbo.t_setting AS t USING (SELECT @Key AS setting_key) AS x ON t.setting_key = x.setting_key
            WHEN MATCHED THEN UPDATE SET setting_value=@Value, updated_at=SYSDATETIME()
            WHEN NOT MATCHED THEN INSERT (setting_key, setting_value) VALUES (@Key, @Value);
            """,
            new { Key = key, Value = value });
}
