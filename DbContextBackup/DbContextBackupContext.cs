using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace DbContextBackup;

public abstract class DbContextBackupContext
{
    protected Action<int, string> ProgressNotifyAction;
    protected Action<string> StateNotifyAction;
    protected DbContextBackupContextTextResource TextResource;
    protected Func<Type, JsonSerializerContext> GetJsonSerializerContextFunc;

    public DbContextBackupContext(
        Func<Type, JsonSerializerContext> getJsonSerializerContextFunc,
        Action<int, string> progressNotify = null,
        Action<string> stateNotify = null,
        DbContextBackupContextTextResource textResource = null)
    {
        GetJsonSerializerContextFunc = getJsonSerializerContextFunc;
        ProgressNotifyAction = progressNotify;
        StateNotifyAction = stateNotify;
        if (textResource == null)
            textResource = new DbContextBackupContextTextResource();
        this.TextResource = textResource;
    }

    protected string GetEntityTypeDisplayName(IEntityType entityType)
    {
        var tableDisplayName = entityType.ClrType
            .GetCustomAttribute<CommentAttribute>()?.Comment;
        if (string.IsNullOrEmpty(tableDisplayName))
            tableDisplayName = entityType.ClrType
                .GetCustomAttribute<DisplayNameAttribute>()?.DisplayName;
        if (string.IsNullOrEmpty(tableDisplayName))
            tableDisplayName = entityType.DisplayName();
        tableDisplayName += $"({entityType.GetTableName()})";
        return tableDisplayName;
    }

    public void Backup(DbContext dbContext, string backupFile, Func<string, string> tableNameProcessor = null, Type[] backupClasses = null)
    {
        using (var stream = File.OpenWrite(backupFile))
            Backup(dbContext, stream, tableNameProcessor, backupClasses);
    }

    public abstract void Backup(DbContext dbContext, Stream backupStream, Func<string, string> tableNameProcessor = null, Type[] backupClasses = null);

    protected void innerBackup(
        DbContext dbContext,
        Func<string, string> tableNameProcessor,
        Type[] backupClasses,
        Action<IEntityType> onBackupClassChangedAction,
        Action<Dictionary<string, object>> onBackupOneRowAction)
    {
        dbContext.Database.EnsureCreated();

        var connection = dbContext.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            connection.Open();

        HashSet<Type> backupClassHashSet = null;
        if (backupClasses != null)
            backupClassHashSet = backupClasses.ToHashSet();
        var entityTypes = dbContext.GetService<IDesignTimeModel>().Model.GetEntityTypes()
            .Where(t =>
            {
                if (backupClassHashSet == null)
                    return true;
                return backupClassHashSet.Contains(t.ClrType);
            }).ToArray();
        var i = 1;
        foreach (var entityType in entityTypes)
        {
            onBackupClassChangedAction?.Invoke(entityType);
            ProgressNotifyAction?.Invoke(i * 100 / entityTypes.Length, $"({i}/{entityTypes.Length}) {GetEntityTypeDisplayName(entityType)})");
            i++;
            var tableName = entityType.GetTableName();
            if (tableNameProcessor != null)
                tableName = tableNameProcessor(tableName);
            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = $"select * from {tableName}";
                try
                {
                    using (var reader = cmd.ExecuteReader())
                    {
                        if (!reader.HasRows)
                            continue;
                        var fieldCount = reader.FieldCount;
                        var fieldList = new List<string>();
                        for (var fieldOrdinal = 0; fieldOrdinal < fieldCount; fieldOrdinal++)
                        {
                            var fieldName = reader.GetName(fieldOrdinal);
                            fieldList.Add(fieldName);
                        }
                        var rowDict = new Dictionary<string, object>();
                        while (reader.Read())
                        {
                            rowDict.Clear();
                            for (var fieldOrdinal = 0; fieldOrdinal < fieldCount; fieldOrdinal++)
                            {
                                var fieldName = fieldList[fieldOrdinal];
                                var fieldValue = reader.GetValue(fieldOrdinal);
                                if (fieldValue == null || fieldValue is DBNull)
                                    continue;
                                if (fieldValue is bool b)
                                    fieldValue = Convert.ToInt32(b);
                                rowDict[fieldName] = fieldValue;
                            }
                            onBackupOneRowAction?.Invoke(rowDict);
                        }
                    }
                }
                catch { }
            }
        }
    }

    public abstract void Check(DbContext dbContext, Stream backupStream, Action<object> modelCheckAction = null);

    public void Check(DbContext dbContext, string backupFile, Action<object> modelCheckAction = null)
    {
        using (var stream = File.OpenRead(backupFile))
            Check(dbContext, stream, modelCheckAction);
    }

    public virtual void Restore(DbContext dbContext, Stream backupStream, Action<object> modelCheckAction = null)
    {
        StateNotifyAction?.Invoke(TextResource.RestoringData);
        Check(dbContext, backupStream, model =>
        {
            modelCheckAction?.Invoke(model);
            try
            {
                dbContext.Add(model);
            }
            catch (Exception ex)
            {
                var type = model.GetType();
                var typeName = type.FullName;
                var jsonSerializerContext = GetJsonSerializerContextFunc(type);
                var dataJson = jsonSerializerContext == null ? model.ToString() : JsonSerializer.Serialize(model, type, jsonSerializerContext);
                throw new DbUpdateException($"将类型[{typeName}]的数据[{dataJson}]写入数据库时失败。", ex);
            }
            dbContext.Add(model);
        });
        StateNotifyAction?.Invoke(TextResource.SavingChanges);
        dbContext.SaveChanges();
    }

    public void Restore(DbContext dbContext, string backupFile, Action<object> modelCheckAction = null)
    {
        using (var stream = File.OpenRead(backupFile))
            Restore(dbContext, stream, modelCheckAction);
    }

    protected JsonValue ConvertToJsonValue(object fieldValue)
    {
        if (fieldValue == null)
            return null;
        if (fieldValue is string)
            return JsonValue.Create((string)fieldValue);
        else if (fieldValue is byte)
            return JsonValue.Create((byte)fieldValue);
        else if (fieldValue is byte?)
            return JsonValue.Create((byte?)fieldValue);
        else if (fieldValue is short)
            return JsonValue.Create((short)fieldValue);
        else if (fieldValue is short?)
            return JsonValue.Create((short?)fieldValue);
        else if (fieldValue is ushort)
            return JsonValue.Create((ushort)fieldValue);
        else if (fieldValue is ushort?)
            return JsonValue.Create((ushort?)fieldValue);
        else if (fieldValue is int)
            return JsonValue.Create((int)fieldValue);
        else if (fieldValue is int?)
            return JsonValue.Create((int?)fieldValue);
        else if (fieldValue is uint)
            return JsonValue.Create((uint)fieldValue);
        else if (fieldValue is uint?)
            return JsonValue.Create((uint?)fieldValue);
        else if (fieldValue is long)
            return JsonValue.Create((long)fieldValue);
        else if (fieldValue is long?)
            return JsonValue.Create((long?)fieldValue);
        else if (fieldValue is ulong)
            return JsonValue.Create((ulong)fieldValue);
        else if (fieldValue is ulong?)
            return JsonValue.Create((ulong?)fieldValue);
        else if (fieldValue is float)
            return JsonValue.Create((float)fieldValue);
        else if (fieldValue is float?)
            return JsonValue.Create((float?)fieldValue);
        else if (fieldValue is double)
            return JsonValue.Create((double)fieldValue);
        else if (fieldValue is double?)
            return JsonValue.Create((double?)fieldValue);
        else if (fieldValue is decimal)
            return JsonValue.Create((decimal)fieldValue);
        else if (fieldValue is decimal?)
            return JsonValue.Create((decimal?)fieldValue);
        else if (fieldValue is DateTime)
            return JsonValue.Create((DateTime)fieldValue);
        else if (fieldValue is DateTime?)
            return JsonValue.Create((DateTime?)fieldValue);
        else if (fieldValue is DateTimeOffset)
            return JsonValue.Create((DateTimeOffset)fieldValue);
        else if (fieldValue is DateTimeOffset?)
            return JsonValue.Create((DateTimeOffset?)fieldValue);
        else if (fieldValue is bool)
            return JsonValue.Create((bool)fieldValue);
        else if (fieldValue is bool?)
            return JsonValue.Create((bool?)fieldValue);
        else if (fieldValue is Guid)
            return JsonValue.Create((Guid)fieldValue);
        else if (fieldValue is Guid?)
            return JsonValue.Create((Guid?)fieldValue);
        else
            throw new NotImplementedException("Unsupported type: " + fieldValue.GetType().FullName);
    }
}
