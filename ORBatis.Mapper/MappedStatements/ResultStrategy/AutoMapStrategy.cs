#region Apache Notice
/*****************************************************************************
 * $Revision: 374175 $
 * $LastChangedDate: 2006-04-25 19:40:27 +0200 (mar., 25 avr. 2006) $
 * $LastChangedBy: gbayon $
 *
 * iBATIS.NET Data Mapper
 * Copyright (C) 2006/2005 - The Apache Software Foundation
 *
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 *
 ********************************************************************************/
#endregion

using IBatisNet.DataMapper.Configuration.ResultMapping;
using IBatisNet.DataMapper.Scope;
using System.Data;

namespace IBatisNet.DataMapper.MappedStatements.ResultStrategy
{
    /// <summary>
    ///     <see cref="IResultStrategy" /> implementation used when implicit 'ResultMap'.
    /// </summary>
    public sealed class AutoMapStrategy : IResultStrategy
    {
        #region IResultStrategy Members
        /// <summary>
        ///     Processes the specified <see cref="IDataReader" />
        ///     a an auto result map is used.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <param name="reader">The reader.</param>
        /// <param name="resultObject">The result object.</param>
        public object Process(RequestScope request, ref IDataReader reader, object resultObject)
        {
            var outObject = resultObject;

            if (outObject == null) outObject = (request.CurrentResultMap as AutoResultMap).CreateInstanceOfResultClass();

            var resultMap = request.CurrentResultMap as AutoResultMap;
            var properties = GetProperties(request, resultMap, reader, ref outObject);

            for (var index = 0; index < properties.Count; index++)
            {
                var property = properties[index];
                resultMap.SetValueOfProperty(ref outObject, property,
                    property.GetDataBaseValue(reader));
            }

            return outObject;
        }
        #endregion

        /// <summary>
        ///     Gets the properties to read from the current result set. Only its first row compares the columns,
        ///     because this runs for every row.
        /// </summary>
        private static ResultPropertyCollection GetProperties(RequestScope request, AutoResultMap resultMap, IDataReader reader, ref object resultObject)
        {
            if (request.Statement.AllowRemapping) return ReaderAutoMapper.Build(request.DataExchangeFactory, reader, ref resultObject);

            if (request.ColumnMap == null) request.ColumnMap = GetColumnMap(request, resultMap, reader, ref resultObject);

            return request.ColumnMap.Properties;
        }

        private static AutoColumnMap GetColumnMap(RequestScope request, AutoResultMap resultMap, IDataReader reader, ref object resultObject)
        {
            var columnMap = resultMap.ColumnMap;
            if (columnMap != null && columnMap.Matches(reader)) return columnMap;

            lock (resultMap)
            {
                columnMap = resultMap.ColumnMap;
                if (columnMap == null || !columnMap.Matches(reader))
                {
                    var properties = ReaderAutoMapper.Build(request.DataExchangeFactory, reader, ref resultObject);
                    columnMap = new AutoColumnMap(reader, properties);
                    resultMap.ColumnMap = columnMap;
                }
            }

            return columnMap;
        }
    }
}
