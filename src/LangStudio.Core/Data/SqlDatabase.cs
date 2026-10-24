using System.Data;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace LangStudio.Core.Data;

/// <summary>
/// SQL Server への薄いアクセス層。値は必ず名前付きパラメーターで渡す（SQL を文字列で組み立てない）。
/// </summary>
public sealed partial class SqlDatabase
{
    public SqlDatabase(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new ArgumentException("接続文字列が指定されていません。", nameof(connectionString));
        }

        ConnectionString = connectionString;
    }

    public string ConnectionString { get; }

    public string DatabaseName => new SqlConnectionStringBuilder(ConnectionString).InitialCatalog;

    public string DescribeTarget()
    {
        var builder = new SqlConnectionStringBuilder(ConnectionString);
        return $"{builder.DataSource} / {builder.InitialCatalog}";
    }

    public SqlConnection OpenConnection()
    {
        var connection = new SqlConnection(ConnectionString);
        connection.Open();
        return connection;
    }

    public bool TryConnect(out string message)
    {
        try
        {
            using var connection = OpenConnection();
            using var command = new SqlCommand("SELECT 1", connection);
            command.ExecuteScalar();
            message = "接続成功: " + DescribeTarget();
            return true;
        }
        catch (SqlException ex)
        {
            message = ex.Message;
            return false;
        }
        catch (InvalidOperationException ex)
        {
            message = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// データベースと表を作る（無ければ）。同梱の Schema.sql を GO で区切って流す。
    /// 接続文字列のデータベース名が LangStudioDb 以外（テスト用など）なら、その名前で作る。
    /// </summary>
    public void EnsureSchema()
    {
        var name = DatabaseName;
        if (string.IsNullOrWhiteSpace(name) || !SafeNameRegex().IsMatch(name))
        {
            throw new InvalidOperationException("データベース名に使えない文字が含まれています: " + name);
        }

        var script = ReadSchemaScript().Replace("LangStudioDb", name, StringComparison.Ordinal);
        var batches = GoRegex().Split(script).Select(b => b.Trim()).Where(b => b.Length > 0).ToList();

        var masterBuilder = new SqlConnectionStringBuilder(ConnectionString) { InitialCatalog = "master" };
        using var connection = new SqlConnection(masterBuilder.ConnectionString);
        connection.Open();
        foreach (var batch in batches)
        {
            if (batch.StartsWith("USE ", StringComparison.OrdinalIgnoreCase))
            {
                connection.ChangeDatabase(name);
                continue;
            }

#pragma warning disable CA2100 // 同梱のスクリプト（利用者の入力を含まない）を流すだけ
            using var command = new SqlCommand(batch, connection) { CommandTimeout = 120 };
#pragma warning restore CA2100
            command.ExecuteNonQuery();
        }
    }

    public static string ReadSchemaScript()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LangStudio.Schema.sql")
                           ?? throw new InvalidOperationException("同梱のスキーマ（Schema.sql）が見つかりません。");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public List<T> Query<T>(string sql, Func<SqlDataReader, T> map, object? parameters = null)
    {
        using var connection = OpenConnection();
        return Query(connection, null, sql, map, parameters);
    }

    public static List<T> Query<T>(SqlConnection connection, SqlTransaction? transaction, string sql, Func<SqlDataReader, T> map, object? parameters = null)
    {
        using var command = CreateCommand(connection, transaction, sql, parameters);
        using var reader = command.ExecuteReader();
        var list = new List<T>();
        while (reader.Read())
        {
            list.Add(map(reader));
        }

        return list;
    }

    public int Execute(string sql, object? parameters = null)
    {
        using var connection = OpenConnection();
        return Execute(connection, null, sql, parameters);
    }

    public static int Execute(SqlConnection connection, SqlTransaction? transaction, string sql, object? parameters = null)
    {
        using var command = CreateCommand(connection, transaction, sql, parameters);
        return command.ExecuteNonQuery();
    }

    public T? Scalar<T>(string sql, object? parameters = null)
    {
        using var connection = OpenConnection();
        return Scalar<T>(connection, null, sql, parameters);
    }

    public static T? Scalar<T>(SqlConnection connection, SqlTransaction? transaction, string sql, object? parameters = null)
    {
        using var command = CreateCommand(connection, transaction, sql, parameters);
        var value = command.ExecuteScalar();
        if (value is null or DBNull)
        {
            return default;
        }

        var target = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        return (T)Convert.ChangeType(value, target, System.Globalization.CultureInfo.InvariantCulture);
    }

    public T InTransaction<T>(Func<SqlConnection, SqlTransaction, T> action)
    {
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted);
        try
        {
            var result = action(connection, transaction);
            transaction.Commit();
            return result;
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    public static SqlCommand CreateCommand(SqlConnection connection, SqlTransaction? transaction, string sql, object? parameters)
    {
#pragma warning disable CA2100 // SQL はこのアプリ内の定数。値はすべてパラメーターで渡す
        var command = new SqlCommand(sql, connection, transaction) { CommandTimeout = 300 };
#pragma warning restore CA2100
        if (parameters is null)
        {
            return command;
        }

        foreach (var property in parameters.GetType().GetProperties())
        {
            var value = property.GetValue(parameters);
            var parameter = command.Parameters.AddWithValue("@" + property.Name, value ?? DBNull.Value);
            if (value is string text)
            {
                parameter.SqlDbType = SqlDbType.NVarChar;
                parameter.Size = text.Length > 4000 ? -1 : 4000;
            }
            else if (value is null && property.PropertyType == typeof(string))
            {
                parameter.SqlDbType = SqlDbType.NVarChar;
                parameter.Size = 4000;
            }
        }

        return command;
    }

    public static string? S(SqlDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? null : reader.GetValue(ordinal).ToString();
    }

    public static int I(SqlDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? 0 : Convert.ToInt32(reader.GetValue(ordinal), System.Globalization.CultureInfo.InvariantCulture);
    }

    public static long L(SqlDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? 0 : Convert.ToInt64(reader.GetValue(ordinal), System.Globalization.CultureInfo.InvariantCulture);
    }

    public static bool B(SqlDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return !reader.IsDBNull(ordinal) && reader.GetBoolean(ordinal);
    }

    public static DateTime? D(SqlDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? null : reader.GetDateTime(ordinal);
    }

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex GoRegex();

    [GeneratedRegex(@"^[A-Za-z0-9_]+$")]
    private static partial Regex SafeNameRegex();
}
