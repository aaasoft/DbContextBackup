using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace DbContextBackup.Excel;

public class XlsxDbContextBackupContext : DbContextBackupContext
{
    private Quick.Excel.XSSFExcelProvider excelProvider = new Quick.Excel.XSSFExcelProvider();

    public XlsxDbContextBackupContext(
        Func<Type, JsonSerializerContext> getJsonSerializerContextFunc,
        Action<int, string> progressNotify = null,
        Action<string> stateNotify = null,
        DbContextBackupContextTextResource textResource = null) : base(getJsonSerializerContextFunc, progressNotify, stateNotify, textResource)
    { }

    private string getPropertyDisplayName(IProperty t)
    {
        string columnDisplayName = default;
        try
        {
            columnDisplayName = t.GetComment();
        }
        catch { }
        if (string.IsNullOrEmpty(columnDisplayName))
            columnDisplayName = t.PropertyInfo?.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName;
        if (string.IsNullOrEmpty(columnDisplayName))
            columnDisplayName = t.FieldInfo?.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName;
        return columnDisplayName;
    }

    public override void Backup(DbContext dbContext, Stream backupStream, Func<string, string> tableNameProcessor = null, Type[] backupClasses = null)
    {
        var tablesDict = new Dictionary<string, Quick.Excel.table>();
        Quick.Excel.table currentTable = null;
        IProperty[] currentTableProperties = null;
        innerBackup(dbContext, tableNameProcessor, backupClasses, entityType =>
        {
            currentTableProperties = entityType.GetProperties().ToArray();
            currentTable = new Quick.Excel.table();
            tablesDict[entityType.GetTableName()] = currentTable;

            var columnCommentRow = new Quick.Excel.tr();
            columnCommentRow.AddRange(currentTableProperties.Select(t => new Quick.Excel.th(getPropertyDisplayName(t))));
            currentTable.Add(columnCommentRow);

            var columnNameRow = new Quick.Excel.tr();
            columnNameRow.AddRange(currentTableProperties.Select(t => new Quick.Excel.th(t.GetColumnName())));
            currentTable.Add(columnNameRow);
        }, row =>
        {
            var dataRow = new Quick.Excel.tr();
            foreach (var prop in currentTableProperties)
            {
                string cellValue = null;
                if (row.TryGetValue(prop.GetColumnName(), out var value))
                {
                    if (value != null && value is not DBNull)
                        cellValue = value.ToString();
                }
                dataRow.Add(new Quick.Excel.td(cellValue));
            }
            currentTable.Add(dataRow);
        });
        excelProvider.ExportTable(tablesDict, backupStream);
    }

    public override void Check(DbContext dbContext, Stream backupStream, Action<object> modelCheckAction = null)
    {
        var entityTypeDict = dbContext.Model.GetEntityTypes().ToDictionary(t => t.GetTableName(), t => t);
        var tableDict = excelProvider.ImportTable(backupStream);
        var totalLength = tableDict.Sum(t => t.Value.Count);
        IEntityType currentEntityType = null;
        long position = 0;
        Action updateProgress = () =>
        {
            ProgressNotifyAction?.Invoke(
            Convert.ToInt32(position * 100 / totalLength),
            currentEntityType == null ?
                null : GetEntityTypeDisplayName(currentEntityType));
        };

        foreach (var tableInfo in tableDict)
        {
            updateProgress();

            var tableName = tableInfo.Key;
            var table = tableInfo.Value;
            //如果表名不存在
            if (!entityTypeDict.TryGetValue(tableName, out currentEntityType))
            {
                position += table.Count;
                continue;
            }
            //如果表里面没有数据
            if (table.Count < 3)
            {
                position += table.Count;
                continue;
            }
            var propertyDict = currentEntityType.GetProperties().ToDictionary(t => t.GetColumnName(), t => t);
            var headRow = table[1];
            var headDict = new Dictionary<int, string>();
            for (var i = 0; i < headRow.Count; i++)
            {
                headDict[i] = headRow[i].value;
            }
            position++;

            for (var i = 2; i < table.Count; i++)
            {
                position++;
                updateProgress();

                var dataRow = table[i];
                var isAllCellEmpty = true;
                var jsonObj = new JsonObject();
                for (var j = 0; j < dataRow.Count; j++)
                {
                    var columnName = headDict[j];
                    var fieldValueStr = dataRow[j].value;
                    if (!string.IsNullOrEmpty(fieldValueStr))
                        isAllCellEmpty = false;
                    object fieldValue = fieldValueStr;
                    var property = propertyDict[columnName];
                    try
                    {
                        if (string.IsNullOrEmpty(fieldValueStr)) { }
                        else if (property.ClrType == typeof(byte) || property.ClrType == typeof(byte?))
                            fieldValue = byte.Parse(fieldValueStr);
                        else if (property.ClrType == typeof(short) || property.ClrType == typeof(short?))
                            fieldValue = short.Parse(fieldValueStr);
                        else if (property.ClrType == typeof(int) || property.ClrType == typeof(int?))
                            fieldValue = int.Parse(fieldValueStr);
                        else if (property.ClrType == typeof(long) || property.ClrType == typeof(long?))
                            fieldValue = long.Parse(fieldValueStr);
                        else if (property.ClrType == typeof(float) || property.ClrType == typeof(float?))
                            fieldValue = float.Parse(fieldValueStr);
                        else if (property.ClrType == typeof(double) || property.ClrType == typeof(double?))
                            fieldValue = double.Parse(fieldValueStr);
                        else if (property.ClrType == typeof(decimal) || property.ClrType == typeof(decimal?))
                            fieldValue = decimal.Parse(fieldValueStr);
                        else if (property.ClrType == typeof(bool) || property.ClrType == typeof(bool?))
                        {
                            switch (fieldValueStr)
                            {
                                case "0":
                                    fieldValue = false;
                                    break;
                                case "1":
                                    fieldValue = true;
                                    break;
                                default:
                                    fieldValue = bool.Parse(fieldValueStr);
                                    break;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        throw new FormatException($"在Sheet[{tableName}]第[{i}]行第[{j}]列处理值[{fieldValueStr}]时出错，字段名[{columnName}]", ex);
                    }
                    jsonObj[columnName] = ConvertToJsonValue(fieldValue);
                }
                if (isAllCellEmpty)
                    continue;
                object item = null;
                try
                {
                    var jsonSerializerContext = GetJsonSerializerContextFunc?.Invoke(currentEntityType.ClrType);
                    if (jsonSerializerContext == null)
                        throw new ArgumentNullException("Can't found JsonSerializerContext for type: " + currentEntityType.ClrType.FullName);
                    item = jsonObj.Deserialize(currentEntityType.ClrType, jsonSerializerContext);
                }
                catch (Exception ex)
                {
                    throw new SerializationException($"将数据[{jsonObj}]反序列化为类型[{currentEntityType.ClrType.FullName}]时失败。", ex);
                }
                try
                {
                    modelCheckAction?.Invoke(item);
                }
                catch (Exception ex)
                {
                    throw new IOException($"检查表[{tableName}]中第[{i + 1}]行数据时出错", ex);
                }
            }
        }
    }
}