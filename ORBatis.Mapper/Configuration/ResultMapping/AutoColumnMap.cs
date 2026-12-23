using System;
using System.Data;

namespace IBatisNet.DataMapper.Configuration.ResultMapping
{
    /// <summary>
    ///     The properties an <see cref="AutoResultMap" /> reads, with the result set columns their positions came from.
    ///     Requests share an instance, so it never changes after construction.
    /// </summary>
    internal sealed class AutoColumnMap
    {
        private readonly string[] _columnNames;

        public AutoColumnMap(IDataRecord record, ResultPropertyCollection properties)
        {
            _columnNames = new string[record.FieldCount];
            for (var i = 0; i < _columnNames.Length; i++) _columnNames[i] = record.GetName(i);

            Properties = properties;
        }

        public ResultPropertyCollection Properties { get; }

        public bool Matches(IDataRecord record)
        {
            if (record.FieldCount != _columnNames.Length) return false;

            for (var i = 0; i < _columnNames.Length; i++)
                if (!string.Equals(record.GetName(i), _columnNames[i], StringComparison.Ordinal))
                    return false;

            return true;
        }
    }
}
