#region Apache Notice
/*****************************************************************************
 * $Revision: 575902 $
 * $LastChangedDate: 2007-09-15 04:40:19 -0600 (Sat, 15 Sep 2007) $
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

#region Using
using IBatisNet.Common.Utilities.Objects;
using IBatisNet.DataMapper.Commands;
using IBatisNet.DataMapper.Configuration.Statements;
using IBatisNet.DataMapper.Exceptions;
using IBatisNet.DataMapper.MappedStatements.PostSelectStrategy;
using IBatisNet.DataMapper.MappedStatements.ResultStrategy;
using IBatisNet.DataMapper.Scope;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
#endregion

namespace IBatisNet.DataMapper.MappedStatements
{
    /// <summary>
    ///     Summary description for MappedStatement.
    /// </summary>
    public class MappedStatement : IMappedStatement
    {
        #region Constructor (s) / Destructor
        /// <summary>
        ///     Constructor
        /// </summary>
        /// <param name="sqlMap">An SqlMap</param>
        /// <param name="statement">An SQL statement</param>
        internal MappedStatement(ISqlMapper sqlMap, IStatement statement)
        {
            SqlMap = sqlMap;
            Statement = statement;
            PreparedCommand = PreparedCommandFactory.GetPreparedCommand(false);
            _resultStrategy = ResultStrategyFactory.Get(Statement);
        }
        #endregion

        /// <summary>
        ///     Event launch on exceute query
        /// </summary>
        public event ExecuteEventHandler Execute;

        #region Fields
        // Magic number used to set the the maximum number of rows returned to 'all'. 
        internal const int NO_MAXIMUM_RESULTS = -1;

        // Magic number used to set the the number of rows skipped to 'none'. 
        internal const int NO_SKIPPED_RESULTS = -1;

        private readonly IResultStrategy _resultStrategy;
        #endregion

        #region Properties
        /// <summary>
        ///     The IPreparedCommand to use
        /// </summary>
        public IPreparedCommand PreparedCommand { get; }

        /// <summary>
        ///     Name used to identify the MappedStatement amongst the others.
        ///     This the name of the SQL statement by default.
        /// </summary>
        public string Id => Statement.Id;

        /// <summary>
        ///     The SQL statment used by this MappedStatement
        /// </summary>
        public IStatement Statement { get; }

        /// <summary>
        ///     The SqlMap used by this MappedStatement
        /// </summary>
        public ISqlMapper SqlMap { get; }
        #endregion

        #region Methods
        /// <summary>
        ///     Retrieve the output parameter and map them on the result object.
        ///     This routine is only use is you specified a ParameterMap and some output attribute
        ///     or if you use a store procedure with output parameter...
        /// </summary>
        /// <param name="request"></param>
        /// <param name="session">The current session.</param>
        /// <param name="result">The result object.</param>
        /// <param name="command">The command sql.</param>
        private void RetrieveOutputParameters(RequestScope request, ISqlMapSession session, IDbCommand command, object result)
        {
            if (request.ParameterMap != null)
            {
                var count = request.ParameterMap.PropertiesList.Count;
                for (var i = 0; i < count; i++)
                {
                    var mapping = request.ParameterMap.GetProperty(i);
                    if (mapping.Direction == ParameterDirection.Output ||
                        mapping.Direction == ParameterDirection.InputOutput)
                    {
                        var parameterName = string.Empty;
                        if (session.DataSource.DbProvider.UseParameterPrefixInParameter == false)
                            parameterName = mapping.ColumnName;
                        else
                            parameterName = session.DataSource.DbProvider.ParameterPrefix +
                                            mapping.ColumnName;

                        if (mapping.TypeHandler == null) // Find the TypeHandler
                            lock (mapping)
                            {
                                if (mapping.TypeHandler == null)
                                {
                                    var propertyType = ObjectProbe.GetMemberTypeForGetter(result, mapping.PropertyName);

                                    mapping.TypeHandler = request.DataExchangeFactory.TypeHandlerFactory.GetTypeHandler(propertyType);
                                }
                            }

                        // Fix IBATISNET-239
                        //"Normalize" System.DBNull parameters
                        var dataParameter = (IDataParameter)command.Parameters[parameterName];
                        var dbValue = dataParameter.Value;

                        object value = null;

                        var wasNull = dbValue == DBNull.Value;
                        if (wasNull)
                        {
                            if (mapping.HasNullValue)
                                value = mapping.TypeHandler.ValueOf(mapping.GetAccessor.MemberType, mapping.NullValue);
                            else
                                value = mapping.TypeHandler.NullValue;
                        }
                        else
                        {
                            value = mapping.TypeHandler.GetDataBaseValue(dataParameter.Value, result.GetType());
                        }

                        request.IsRowDataFound = request.IsRowDataFound || value != null;

                        request.ParameterMap.SetOutputParameter(ref result, mapping, value);
                    }
                }
            }
        }


        #region ExecuteForObject
        /// <summary>
        ///     Executes an SQL statement that returns a single row as an Object.
        /// </summary>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <returns>The object</returns>
        public virtual object ExecuteQueryForObject(ISqlMapSession session, object parameterObject)
        {
            return ExecuteQueryForObject(session, parameterObject, null);
        }


        /// <summary>
        ///     Executes an SQL statement that returns a single row as an Object of the type of
        ///     the resultObject passed in as a parameter.
        /// </summary>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <param name="resultObject">The result object.</param>
        /// <returns>The object</returns>
        public virtual object ExecuteQueryForObject(ISqlMapSession session, object parameterObject, object resultObject)
        {
            object obj = null;
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);

            PreparedCommand.Create(request, session, Statement, parameterObject);

            obj = RunQueryForObject(request, session, parameterObject, resultObject);

            return obj;
        }

        public dynamic ExecuteQueryForDynamicObject(ISqlMapSession session, object parameterObject)
        {
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);

            PreparedCommand.Create(request, session, Statement, parameterObject);

            var obj = RunQueryForDynamicObject(request, session, parameterObject);

            return obj;
        }

        /// <summary>
        ///     Executes an SQL statement that returns a single row as an Object of the type of
        ///     the resultObject passed in as a parameter.
        /// </summary>
        /// <param name="request">The request scope.</param>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <param name="resultObject">The result object.</param>
        /// <returns>The object</returns>
        internal dynamic RunQueryForDynamicObject(RequestScope request, ISqlMapSession session, object parameterObject)
        {
            var resultObject = default(dynamic);

            using (var command = request.IDbCommand)
            {
                var reader = command.ExecuteReader();
                try
                {
                    while (reader.Read())
                    {
                        object obj = _resultStrategy.Process(request, ref reader, resultObject);
                        if (obj != BaseStrategy.SKIP) resultObject = obj;
                    }
                }
                finally
                {
                    reader.Close();
                    reader.Dispose();
                }

                ExecutePostSelect(request);

                #region remark
                // If you are using the OleDb data provider (as you are), you need to close the
                // DataReader before output parameters are visible.
                #endregion

                RetrieveOutputParameters(request, session, command, parameterObject);
            }

            RaiseExecuteEvent();

            return resultObject;
        }

        /// <summary>
        ///     Executes an SQL statement that returns a single row as an Object of the type of
        ///     the resultObject passed in as a parameter.
        /// </summary>
        /// <param name="request">The request scope.</param>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <param name="resultObject">The result object.</param>
        /// <returns>The object</returns>
        internal object RunQueryForObject(RequestScope request, ISqlMapSession session, object parameterObject, object resultObject)
        {
            var result = resultObject;

            using (var command = request.IDbCommand)
            {
                var reader = command.ExecuteReader();
                try
                {
                    while (reader.Read())
                    {
                        var obj = _resultStrategy.Process(request, ref reader, resultObject);
                        if (obj != BaseStrategy.SKIP) result = obj;
                    }
                }
                finally
                {
                    reader.Close();
                    reader.Dispose();
                }

                ExecutePostSelect(request);

                #region remark
                // If you are using the OleDb data provider (as you are), you need to close the
                // DataReader before output parameters are visible.
                #endregion

                RetrieveOutputParameters(request, session, command, parameterObject);
            }

            RaiseExecuteEvent();

            return result;
        }
        #endregion

        #region ExecuteForObject .NET 2.0
        /// <summary>
        ///     Executes an SQL statement that returns a single row as an Object.
        /// </summary>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <returns>The object</returns>
        public virtual T ExecuteQueryForObject<T>(ISqlMapSession session, object parameterObject)
        {
            return ExecuteQueryForObject(session, parameterObject, default(T));
        }


        /// <summary>
        ///     Executes an SQL statement that returns a single row as an Object of the type of
        ///     the resultObject passed in as a parameter.
        /// </summary>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <param name="resultObject">The result object.</param>
        /// <returns>The object</returns>
        public virtual T ExecuteQueryForObject<T>(ISqlMapSession session, object parameterObject, T resultObject)
        {
            var obj = default(T);
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);

            PreparedCommand.Create(request, session, Statement, parameterObject);

            obj = RunQueryForObject(request, session, parameterObject, resultObject);

            return obj;
        }


        /// <summary>
        ///     Executes an SQL statement that returns a single row as an Object of the type of
        ///     the resultObject passed in as a parameter.
        /// </summary>
        /// <param name="request">The request scope.</param>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <param name="resultObject">The result object.</param>
        /// <returns>The object</returns>
        internal T RunQueryForObject<T>(RequestScope request, ISqlMapSession session, object parameterObject, T resultObject)
        {
            var result = resultObject;

            using (var command = request.IDbCommand)
            {
                var reader = command.ExecuteReader();
                try
                {
                    while (reader.Read())
                    {
                        var obj = _resultStrategy.Process(request, ref reader, resultObject);
                        if (obj != BaseStrategy.SKIP) result = (T)obj;
                    }
                }
                finally
                {
                    reader.Close();
                    reader.Dispose();
                }

                ExecutePostSelect(request);

                #region remark
                // If you are using the OleDb data provider, you need to close the
                // DataReader before output parameters are visible.
                #endregion

                RetrieveOutputParameters(request, session, command, parameterObject);
            }

            RaiseExecuteEvent();

            return result;
        }
        #endregion

        #region ExecuteQueryForList
        /// <summary>
        ///     Runs a query with a custom object that gets a chance
        ///     to deal with each row as it is processed.
        /// </summary>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <param name="rowDelegate"></param>
        public virtual IList ExecuteQueryForRowDelegate(ISqlMapSession session, object parameterObject, RowDelegate rowDelegate)
        {
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);

            PreparedCommand.Create(request, session, Statement, parameterObject);

            if (rowDelegate == null) throw new DataMapperException("A null RowDelegate was passed to QueryForRowDelegate.");

            return RunQueryForList(request, session, parameterObject, null, rowDelegate);
        }

        /// <summary>
        ///     Runs a query with a custom object that gets a chance
        ///     to deal with each row as it is processed.
        /// </summary>
        /// <param name="session">The session used to execute the statement</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL. </param>
        /// <param name="keyProperty">The property of the result object to be used as the key. </param>
        /// <param name="valueProperty">The property of the result object to be used as the value (or null)</param>
        /// <param name="rowDelegate"></param>
        /// <returns>A hashtable of object containing the rows keyed by keyProperty.</returns>
        /// <exception cref="DataMapperException">If a transaction is not in progress, or the database throws an exception.</exception>
        public virtual IDictionary ExecuteQueryForMapWithRowDelegate(ISqlMapSession session, object parameterObject, string keyProperty, string valueProperty, DictionaryRowDelegate rowDelegate)
        {
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);

            if (rowDelegate == null) throw new DataMapperException("A null DictionaryRowDelegate was passed to QueryForMapWithRowDelegate.");

            PreparedCommand.Create(request, session, Statement, parameterObject);

            return RunQueryForMap(request, session, parameterObject, keyProperty, valueProperty, rowDelegate);
        }


        /// <summary>
        ///     Executes the SQL and retuns all rows selected. This is exactly the same as
        ///     calling ExecuteQueryForList(session, parameterObject, NO_SKIPPED_RESULTS, NO_MAXIMUM_RESULTS).
        /// </summary>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <returns>A List of result objects.</returns>
        public virtual IList ExecuteQueryForList(ISqlMapSession session, object parameterObject)
        {
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);

            PreparedCommand.Create(request, session, Statement, parameterObject);

            return RunQueryForList(request, session, parameterObject, null, null);
        }


        /// <summary>
        ///     Executes the SQL and retuns a subset of the rows selected.
        /// </summary>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <param name="skipResults">The number of rows to skip over.</param>
        /// <param name="maxResults">The maximum number of rows to return.</param>
        /// <returns>A List of result objects.</returns>
        public virtual IList ExecuteQueryForList(ISqlMapSession session, object parameterObject, int skipResults, int maxResults)
        {
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);

            PreparedCommand.Create(request, session, Statement, parameterObject);

            return RunQueryForList(request, session, parameterObject, skipResults, maxResults);
        }

        /// <summary>
        ///     Runs the query for list.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <param name="skipResults">The number of rows to skip over.</param>
        /// <param name="maxResults">The maximum number of rows to return.</param>
        /// <returns>A List of result objects.</returns>
        internal IList RunQueryForList(RequestScope request, ISqlMapSession session, object parameterObject, int skipResults, int maxResults)
        {
            IList list = null;

            using (var command = request.IDbCommand)
            {
                if (Statement.ListClass == null)
                    list = new ArrayList();
                else
                    list = Statement.CreateInstanceOfListClass();

                var reader = command.ExecuteReader();

                try
                {
                    // skip results
                    for (var i = 0; i < skipResults; i++)
                        if (!reader.Read())
                            break;

                    // Get Results
                    var resultsFetched = 0;
                    while ((maxResults == NO_MAXIMUM_RESULTS || resultsFetched < maxResults)
                           && reader.Read())
                    {
                        var obj = _resultStrategy.Process(request, ref reader, null);
                        if (obj != BaseStrategy.SKIP) list.Add(obj);
                        resultsFetched++;
                    }
                }
                finally
                {
                    reader.Close();
                    reader.Dispose();
                }

                ExecutePostSelect(request);

                RetrieveOutputParameters(request, session, command, parameterObject);
            }

            return list;
        }

        /// <summary>
        ///     Executes the SQL and retuns a List of result objects.
        /// </summary>
        /// <param name="request">The request scope.</param>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <param name="resultObject">A strongly typed collection of result objects.</param>
        /// <param name="rowDelegate"></param>
        /// <returns>A List of result objects.</returns>
        internal IList RunQueryForList(RequestScope request, ISqlMapSession session, object parameterObject, IList resultObject, RowDelegate rowDelegate)
        {
            var list = resultObject;

            using (var command = request.IDbCommand)
            {
                if (resultObject == null)
                {
                    if (Statement.ListClass == null)
                        list = new ArrayList();
                    else
                        list = Statement.CreateInstanceOfListClass();
                }

                var reader = command.ExecuteReader();

                try
                {
                    do
                    {
                        if (rowDelegate == null)
                            while (reader.Read())
                            {
                                var obj = _resultStrategy.Process(request, ref reader, null);
                                if (obj != BaseStrategy.SKIP) list.Add(obj);
                            }
                        else
                            while (reader.Read())
                            {
                                var obj = _resultStrategy.Process(request, ref reader, null);
                                rowDelegate(obj, parameterObject, list);
                            }
                    } while (reader.NextResult());
                }
                finally
                {
                    reader.Close();
                    reader.Dispose();
                }

                ExecutePostSelect(request);
                RetrieveOutputParameters(request, session, command, parameterObject);
            }

            return list;
        }


        /// <summary>
        ///     Executes the SQL and and fill a strongly typed collection.
        /// </summary>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <param name="resultObject">A strongly typed collection of result objects.</param>
        public virtual void ExecuteQueryForList(ISqlMapSession session, object parameterObject, IList resultObject)
        {
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);

            PreparedCommand.Create(request, session, Statement, parameterObject);

            RunQueryForList(request, session, parameterObject, resultObject, null);
        }
        #endregion

        #region ExecuteQueryForList .NET 2.0
        /// <summary>
        ///     Runs a query with a custom object that gets a chance
        ///     to deal with each row as it is processed.
        /// </summary>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <param name="rowDelegate"></param>
        public virtual IList<T> ExecuteQueryForRowDelegate<T>(ISqlMapSession session, object parameterObject, RowDelegate<T> rowDelegate)
        {
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);

            PreparedCommand.Create(request, session, Statement, parameterObject);

            if (rowDelegate == null) throw new DataMapperException("A null RowDelegate was passed to QueryForRowDelegate.");
            return RunQueryForList(request, session, parameterObject, null, rowDelegate);
        }


        /// <summary>
        ///     Executes the SQL and retuns all rows selected. This is exactly the same as
        ///     calling ExecuteQueryForList(session, parameterObject, NO_SKIPPED_RESULTS, NO_MAXIMUM_RESULTS).
        /// </summary>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <returns>A List of result objects.</returns>
        public virtual IList<T> ExecuteQueryForList<T>(ISqlMapSession session, object parameterObject)
        {
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);

            PreparedCommand.Create(request, session, Statement, parameterObject);

            return RunQueryForList<T>(request, session, parameterObject, null, null);
        }


        /// <summary>
        ///     Executes the SQL and retuns a subset of the rows selected.
        /// </summary>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <param name="skipResults">The number of rows to skip over.</param>
        /// <param name="maxResults">The maximum number of rows to return.</param>
        /// <returns>A List of result objects.</returns>
        public virtual IList<T> ExecuteQueryForList<T>(ISqlMapSession session, object parameterObject, int skipResults, int maxResults)
        {
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);

            PreparedCommand.Create(request, session, Statement, parameterObject);

            return RunQueryForList<T>(request, session, parameterObject, skipResults, maxResults);
        }


        /// <summary>
        ///     Executes the SQL and retuns a List of result objects.
        /// </summary>
        /// <param name="request">The request scope.</param>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <param name="skipResults">The number of rows to skip over.</param>
        /// <param name="maxResults">The maximum number of rows to return.</param>
        /// <returns>A List of result objects.</returns>
        internal IList<T> RunQueryForList<T>(RequestScope request, ISqlMapSession session, object parameterObject, int skipResults, int maxResults)
        {
            IList<T> list = null;

            using (var command = request.IDbCommand)
            {
                if (Statement.ListClass == null)
                    list = new List<T>();
                else
                    list = Statement.CreateInstanceOfGenericListClass<T>();

                var reader = command.ExecuteReader();
                try
                {
                    // skip results
                    for (var i = 0; i < skipResults; i++)
                        if (!reader.Read())
                            break;

                    var resultsFetched = 0;
                    while ((maxResults == NO_MAXIMUM_RESULTS || resultsFetched < maxResults)
                           && reader.Read())
                    {
                        var obj = _resultStrategy.Process(request, ref reader, null);
                        if (obj != BaseStrategy.SKIP) list.Add((T)obj);
                        resultsFetched++;
                    }
                }
                finally
                {
                    reader.Close();
                    reader.Dispose();
                }

                ExecutePostSelect(request);

                RetrieveOutputParameters(request, session, command, parameterObject);
            }

            return list;
        }

        /// <summary>
        ///     Executes the SQL and retuns a List of result objects.
        /// </summary>
        /// <param name="request">The request scope.</param>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <param name="resultObject">The result object</param>
        /// <param name="rowDelegate"></param>
        /// <returns>A List of result objects.</returns>
        internal IList<T> RunQueryForList<T>(RequestScope request, ISqlMapSession session,
            object parameterObject, IList<T> resultObject, RowDelegate<T> rowDelegate)
        {
            var list = resultObject;

            using (var command = request.IDbCommand)
            {
                if (resultObject == null)
                {
                    if (Statement.ListClass == null)
                        list = new List<T>();
                    else
                        list = Statement.CreateInstanceOfGenericListClass<T>();
                }

                var reader = command.ExecuteReader();
                try
                {
                    do
                    {
                        if (rowDelegate == null)
                            while (reader.Read())
                            {
                                var obj = _resultStrategy.Process(request, ref reader, null);
                                if (obj != BaseStrategy.SKIP) list.Add((T)obj);
                            }
                        else
                            while (reader.Read())
                            {
                                var obj = (T)_resultStrategy.Process(request, ref reader, null);
                                rowDelegate(obj, parameterObject, list);
                            }
                    } while (reader.NextResult());
                }
                finally
                {
                    reader.Close();
                    reader.Dispose();
                }

                ExecutePostSelect(request);
                RetrieveOutputParameters(request, session, command, parameterObject);
            }

            return list;
        }

        /// <summary>
        ///     Executes the SQL and and fill a strongly typed collection.
        /// </summary>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <param name="resultObject">A strongly typed collection of result objects.</param>
        public virtual void ExecuteQueryForList<T>(ISqlMapSession session, object parameterObject, IList<T> resultObject)
        {
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);

            PreparedCommand.Create(request, session, Statement, parameterObject);

            RunQueryForList(request, session, parameterObject, resultObject, null);
        }
        #endregion

        #region ExecuteUpdate, ExecuteInsert
        /// <summary>
        ///     Execute an update statement. Also used for delete statement.
        ///     Return the number of row effected.
        /// </summary>
        /// <param name="session">The session used to execute the statement.</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <returns>The number of row effected.</returns>
        public virtual int ExecuteUpdate(ISqlMapSession session, object parameterObject)
        {
            var rows = 0; // the number of rows affected
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);

            PreparedCommand.Create(request, session, Statement, parameterObject);

            using (var command = request.IDbCommand)
            {
                rows = command.ExecuteNonQuery();

                //ExecutePostSelect(request);

                RetrieveOutputParameters(request, session, command, parameterObject);
            }

            RaiseExecuteEvent();

            return rows;
        }


        /// <summary>
        ///     Execute an insert statement. Fill the parameter object with
        ///     the ouput parameters if any, also could return the insert generated key
        /// </summary>
        /// <param name="session">The session</param>
        /// <param name="parameterObject">The parameter object used to fill the statement.</param>
        /// <returns>Can return the insert generated key.</returns>
        public virtual object ExecuteInsert(ISqlMapSession session, object parameterObject)
        {
            object generatedKey = null;
            SelectKey selectKeyStatement = null;
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);

            if (Statement is Insert) selectKeyStatement = ((Insert)Statement).SelectKey;

            if (selectKeyStatement != null && !selectKeyStatement.isAfter)
            {
                var mappedStatement = SqlMap.GetMappedStatement(selectKeyStatement.Id);
                generatedKey = mappedStatement.ExecuteQueryForObject(session, parameterObject);

                ObjectProbe.SetMemberValue(parameterObject, selectKeyStatement.PropertyName, generatedKey,
                    request.DataExchangeFactory.ObjectFactory,
                    request.DataExchangeFactory.AccessorFactory);
            }

            PreparedCommand.Create(request, session, Statement, parameterObject);
            using (var command = request.IDbCommand)
            {
                if (Statement is Insert)
                {
                    command.ExecuteNonQuery();
                }
                // Retrieve output parameter if the result class is specified
                else if (Statement is Procedure && Statement.ResultClass != null &&
                         SqlMap.TypeHandlerFactory.IsSimpleType(Statement.ResultClass))
                {
                    IDataParameter returnValueParameter = command.CreateParameter();
                    returnValueParameter.Direction = ParameterDirection.ReturnValue;
                    command.Parameters.Add(returnValueParameter);

                    command.ExecuteNonQuery();
                    generatedKey = returnValueParameter.Value;

                    var typeHandler = SqlMap.TypeHandlerFactory.GetTypeHandler(Statement.ResultClass);
                    generatedKey = typeHandler.GetDataBaseValue(generatedKey, Statement.ResultClass);
                }
                else
                {
                    generatedKey = command.ExecuteScalar();
                    if (Statement.ResultClass != null &&
                        SqlMap.TypeHandlerFactory.IsSimpleType(Statement.ResultClass))
                    {
                        var typeHandler = SqlMap.TypeHandlerFactory.GetTypeHandler(Statement.ResultClass);
                        generatedKey = typeHandler.GetDataBaseValue(generatedKey, Statement.ResultClass);
                    }
                }

                if (selectKeyStatement != null && selectKeyStatement.isAfter)
                {
                    if (!TryReadGeneratedKey(session, command, selectKeyStatement, out generatedKey))
                    {
                        var mappedStatement = SqlMap.GetMappedStatement(selectKeyStatement.Id);
                        generatedKey = mappedStatement.ExecuteQueryForObject(session, parameterObject);
                    }

                    ObjectProbe.SetMemberValue(parameterObject, selectKeyStatement.PropertyName, generatedKey,
                        request.DataExchangeFactory.ObjectFactory,
                        request.DataExchangeFactory.AccessorFactory);
                }

                //ExecutePostSelect(request);

                RetrieveOutputParameters(request, session, command, parameterObject);
            }

            RaiseExecuteEvent();

            return generatedKey;
        }

        /// <summary>
        ///     Takes a post selectKey's value from the provider's <see cref="IGeneratedKeyReader" />. False when no reader is
        ///     configured, the result class is not a simple type, or the command's reply carries no key.
        /// </summary>
        private bool TryReadGeneratedKey(ISqlMapSession session, IDbCommand command, SelectKey selectKey, out object generatedKey)
        {
            generatedKey = null;

            var reader = session.DataSource.DbProvider.GeneratedKeyReader;

            if (reader == null || selectKey.ResultClass == null || !SqlMap.TypeHandlerFactory.IsSimpleType(selectKey.ResultClass))
                return false;

            var providerCommand = command is Commands.DbCommandDecorator decorator ? decorator.InnerCommand : command;
            var value = reader.ReadGeneratedKey(providerCommand);

            if (value == null)
                return false;

            generatedKey = SqlMap.TypeHandlerFactory.GetTypeHandler(selectKey.ResultClass).GetDataBaseValue(value, selectKey.ResultClass);

            return true;
        }
        #endregion

        #region ExecuteQueryForMap
        /// <summary>
        ///     Executes the SQL and retuns all rows selected in a map that is keyed on the property named
        ///     in the keyProperty parameter.  The value at each key will be the value of the property specified
        ///     in the valueProperty parameter.  If valueProperty is null, the entire result object will be entered.
        /// </summary>
        /// <param name="session">The session used to execute the statement</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL. </param>
        /// <param name="keyProperty">The property of the result object to be used as the key. </param>
        /// <param name="valueProperty">The property of the result object to be used as the value (or null)</param>
        /// <returns>A hashtable of object containing the rows keyed by keyProperty.</returns>
        /// <exception cref="DataMapperException">If a transaction is not in progress, or the database throws an exception.</exception>
        public virtual IDictionary ExecuteQueryForMap(ISqlMapSession session, object parameterObject, string keyProperty, string valueProperty)
        {
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);

            PreparedCommand.Create(request, session, Statement, parameterObject);

            return RunQueryForMap(request, session, parameterObject, keyProperty, valueProperty, null);
        }


        /// <summary>
        ///     Executes the SQL and retuns all rows selected in a map that is keyed on the property named
        ///     in the keyProperty parameter.  The value at each key will be the value of the property specified
        ///     in the valueProperty parameter.  If valueProperty is null, the entire result object will be entered.
        /// </summary>
        /// <param name="request">The request scope.</param>
        /// <param name="session">The session used to execute the statement</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <param name="keyProperty">The property of the result object to be used as the key.</param>
        /// <param name="valueProperty">The property of the result object to be used as the value (or null)</param>
        /// <param name="rowDelegate">A delegate called once per row in the QueryForMapWithRowDelegate method</param>
        /// <returns>A hashtable of object containing the rows keyed by keyProperty.</returns>
        /// <exception cref="DataMapperException">If a transaction is not in progress, or the database throws an exception.</exception>
        internal IDictionary RunQueryForMap(RequestScope request,
            ISqlMapSession session,
            object parameterObject,
            string keyProperty,
            string valueProperty,
            DictionaryRowDelegate rowDelegate)
        {
            IDictionary map = new Hashtable();

            using (var command = request.IDbCommand)
            {
                var reader = command.ExecuteReader();
                try
                {
                    if (rowDelegate == null)
                        while (reader.Read())
                        {
                            var obj = _resultStrategy.Process(request, ref reader, null);
                            var key = ObjectProbe.GetMemberValue(obj, keyProperty, request.DataExchangeFactory.AccessorFactory);
                            var value = obj;
                            if (valueProperty != null) value = ObjectProbe.GetMemberValue(obj, valueProperty, request.DataExchangeFactory.AccessorFactory);
                            map.Add(key, value);
                        }
                    else
                        while (reader.Read())
                        {
                            var obj = _resultStrategy.Process(request, ref reader, null);
                            var key = ObjectProbe.GetMemberValue(obj, keyProperty, request.DataExchangeFactory.AccessorFactory);
                            var value = obj;
                            if (valueProperty != null) value = ObjectProbe.GetMemberValue(obj, valueProperty, request.DataExchangeFactory.AccessorFactory);
                            rowDelegate(key, value, parameterObject, map);
                        }
                }
                finally
                {
                    reader.Close();
                    reader.Dispose();
                }

                ExecutePostSelect(request);
            }

            return map;
        }

        /// <summary>
        ///     Executes the SQL and retuns all rows selected in a map that is keyed on the property named
        ///     in the keyProperty parameter.  The value at each key will be the value of the property specified
        ///     in the valueProperty parameter.  If valueProperty is null, the entire result object will be entered.
        /// </summary>
        /// <param name="session">The session used to execute the statement</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL. </param>
        /// <param name="keyProperty">The property of the result object to be used as the key. </param>
        /// <param name="valueProperty">The property of the result object to be used as the value (or null)</param>
        /// <returns>A IDictionary of object containing the rows keyed by keyProperty.</returns>
        /// <exception cref="IBatisNet.DataMapper.Exceptions.DataMapperException">
        ///     If a transaction is not in progress, or the
        ///     database throws an exception.
        /// </exception>
        public virtual IDictionary<K, V> ExecuteQueryForDictionary<K, V>(ISqlMapSession session, object parameterObject, string keyProperty, string valueProperty)
        {
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);

            PreparedCommand.Create(request, session, Statement, parameterObject);

            return RunQueryForDictionary<K, V>(request, session, parameterObject, keyProperty, valueProperty, null);
        }

        /// <summary>
        ///     Runs a query with a custom object that gets a chance
        ///     to deal with each row as it is processed.
        /// </summary>
        /// <param name="session">The session used to execute the statement</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL. </param>
        /// <param name="keyProperty">The property of the result object to be used as the key. </param>
        /// <param name="valueProperty">The property of the result object to be used as the value (or null)</param>
        /// <param name="rowDelegate">A delegate called once per row in the QueryForDictionary method</param>
        /// <returns>A hashtable of object containing the rows keyed by keyProperty.</returns>
        /// <exception cref="DataMapperException">If a transaction is not in progress, or the database throws an exception.</exception>
        public virtual IDictionary<K, V> ExecuteQueryForDictionary<K, V>(ISqlMapSession session, object parameterObject, string keyProperty, string valueProperty, DictionaryRowDelegate<K, V> rowDelegate)
        {
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);

            if (rowDelegate == null) throw new DataMapperException("A null DictionaryRowDelegate was passed to QueryForDictionary.");

            PreparedCommand.Create(request, session, Statement, parameterObject);

            return RunQueryForDictionary(request, session, parameterObject, keyProperty, valueProperty, rowDelegate);
        }

        /// <summary>
        ///     Executes the SQL and retuns all rows selected in a map that is keyed on the property named
        ///     in the keyProperty parameter.  The value at each key will be the value of the property specified
        ///     in the valueProperty parameter.  If valueProperty is null, the entire result object will be entered.
        /// </summary>
        /// <param name="request">The request scope.</param>
        /// <param name="session">The session used to execute the statement</param>
        /// <param name="parameterObject">The object used to set the parameters in the SQL.</param>
        /// <param name="keyProperty">The property of the result object to be used as the key.</param>
        /// <param name="valueProperty">The property of the result object to be used as the value (or null)</param>
        /// <param name="rowDelegate">A delegate called once per row in the QueryForMapWithRowDelegate method</param>
        /// <returns>A IDictionary of object containing the rows keyed by keyProperty.</returns>
        /// <exception cref="DataMapperException">If a transaction is not in progress, or the database throws an exception.</exception>
        internal IDictionary<K, V> RunQueryForDictionary<K, V>(RequestScope request,
            ISqlMapSession session,
            object parameterObject,
            string keyProperty,
            string valueProperty,
            DictionaryRowDelegate<K, V> rowDelegate)
        {
            IDictionary<K, V> map = new Dictionary<K, V>();

            using (var command = request.IDbCommand)
            {
                var reader = command.ExecuteReader();
                try
                {
                    if (rowDelegate == null)
                        while (reader.Read())
                        {
                            var obj = _resultStrategy.Process(request, ref reader, null);
                            var key = (K)ObjectProbe.GetMemberValue(obj, keyProperty, request.DataExchangeFactory.AccessorFactory);
                            var value = default(V);
                            if (valueProperty != null)
                                value = (V)ObjectProbe.GetMemberValue(obj, valueProperty, request.DataExchangeFactory.AccessorFactory);
                            else
                                value = (V)obj;
                            map.Add(key, value);
                        }
                    else
                        while (reader.Read())
                        {
                            var obj = _resultStrategy.Process(request, ref reader, null);
                            var key = (K)ObjectProbe.GetMemberValue(obj, keyProperty, request.DataExchangeFactory.AccessorFactory);
                            var value = default(V);
                            if (valueProperty != null)
                                value = (V)ObjectProbe.GetMemberValue(obj, valueProperty, request.DataExchangeFactory.AccessorFactory);
                            else
                                value = (V)obj;
                            rowDelegate(key, value, parameterObject, map);
                        }
                }
                finally
                {
                    reader.Close();
                    reader.Dispose();
                }

                ExecutePostSelect(request);
            }

            return map;
        }
        #endregion


        #region Async
        internal static DbCommand UnwrapDbCommand(IDbCommand command)
        {
            if (command is DbCommand db) return db;
            if (command is Commands.DbCommandDecorator decorator) return (DbCommand)decorator.InnerCommand;
            throw new DataMapperException("Cannot obtain DbCommand for async execution. The IDbCommand type " + command.GetType().Name + " is not supported.");
        }

        /// <summary>
        ///     Executes an SQL statement that returns a single row as an Object.
        /// </summary>
        public virtual Task<T> ExecuteQueryForObjectAsync<T>(ISqlMapSession session, object parameterObject, CancellationToken cancellationToken = default)
        {
            return ExecuteQueryForObjectAsync(session, parameterObject, default(T), cancellationToken);
        }

        /// <summary>
        ///     Executes an SQL statement that returns a single row as an Object of the type of
        ///     the resultObject passed in as a parameter.
        /// </summary>
        public virtual Task<T> ExecuteQueryForObjectAsync<T>(ISqlMapSession session, object parameterObject, T resultObject, CancellationToken cancellationToken = default)
        {
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);
            PreparedCommand.Create(request, session, Statement, parameterObject);
            return RunQueryForObjectAsync(request, session, parameterObject, resultObject, cancellationToken);
        }

        internal async Task<T> RunQueryForObjectAsync<T>(RequestScope request, ISqlMapSession session, object parameterObject, T resultObject, CancellationToken cancellationToken)
        {
            await session.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

            var result = resultObject;

            using (var command = request.IDbCommand)
            {
                request.MoveNextResultMap();
                var dbCommand = UnwrapDbCommand(command);
                var dbReader = await dbCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                IDataReader reader = new Commands.DataReaderDecorator(dbReader, request);
                try
                {
                    while (await dbReader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        var obj = _resultStrategy.Process(request, ref reader, resultObject);
                        if (obj != BaseStrategy.SKIP) result = (T)obj;
                    }
                }
                finally
                {
                    reader.Close();
                    reader.Dispose();
                }

                ExecutePostSelect(request);
                RetrieveOutputParameters(request, session, command, parameterObject);
            }

            RaiseExecuteEvent();
            return result;
        }

        /// <summary>
        ///     Executes the SQL and retuns all rows selected.
        /// </summary>
        public virtual async Task<IList<T>> ExecuteQueryForListAsync<T>(ISqlMapSession session, object parameterObject, CancellationToken cancellationToken = default)
        {
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);
            PreparedCommand.Create(request, session, Statement, parameterObject);

            var list = Statement.ListClass == null ? new List<T>() : Statement.CreateInstanceOfGenericListClass<T>();
            await RunQueryForListAsync(request, session, parameterObject, list, cancellationToken).ConfigureAwait(false);
            return list;
        }

        /// <summary>
        ///     Executes the SQL and retuns a subset of the rows selected.
        /// </summary>
        public virtual Task<IList<T>> ExecuteQueryForListAsync<T>(ISqlMapSession session, object parameterObject, int skipResults, int maxResults, CancellationToken cancellationToken = default)
        {
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);
            PreparedCommand.Create(request, session, Statement, parameterObject);
            return RunQueryForListAsync<T>(request, session, parameterObject, skipResults, maxResults, cancellationToken);
        }

        internal async Task<IList<T>> RunQueryForListAsync<T>(RequestScope request, ISqlMapSession session, object parameterObject, int skipResults, int maxResults, CancellationToken cancellationToken)
        {
            await session.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

            IList<T> list;

            using (var command = request.IDbCommand)
            {
                if (Statement.ListClass == null)
                    list = new List<T>();
                else
                    list = Statement.CreateInstanceOfGenericListClass<T>();

                request.MoveNextResultMap();
                var dbCommand = UnwrapDbCommand(command);
                var dbReader = await dbCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                IDataReader reader = new Commands.DataReaderDecorator(dbReader, request);
                try
                {
                    for (var i = 0; i < skipResults; i++)
                        if (!await dbReader.ReadAsync(cancellationToken).ConfigureAwait(false))
                            break;

                    var resultsFetched = 0;
                    while ((maxResults == NO_MAXIMUM_RESULTS || resultsFetched < maxResults)
                           && await dbReader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        var obj = _resultStrategy.Process(request, ref reader, null);
                        if (obj != BaseStrategy.SKIP) list.Add((T)obj);
                        resultsFetched++;
                    }
                }
                finally
                {
                    reader.Close();
                    reader.Dispose();
                }

                ExecutePostSelect(request);
                RetrieveOutputParameters(request, session, command, parameterObject);
            }

            return list;
        }

        /// <summary>
        ///     Executes the SQL and fills a strongly typed collection.
        /// </summary>
        public virtual Task ExecuteQueryForListAsync<T>(ISqlMapSession session, object parameterObject, IList<T> resultObject, CancellationToken cancellationToken = default)
        {
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);
            PreparedCommand.Create(request, session, Statement, parameterObject);
            return RunQueryForListAsync(request, session, parameterObject, resultObject, cancellationToken);
        }

        internal async Task RunQueryForListAsync<T>(RequestScope request, ISqlMapSession session, object parameterObject, IList<T> resultObject, CancellationToken cancellationToken)
        {
            await session.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

            using (var command = request.IDbCommand)
            {
                var dbCommand = UnwrapDbCommand(command);
                var dbReader = await dbCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                IDataReader reader = new Commands.DataReaderDecorator(dbReader, request);
                try
                {
                    do
                    {
                        request.MoveNextResultMap();
                        while (await dbReader.ReadAsync(cancellationToken).ConfigureAwait(false))
                        {
                            var obj = _resultStrategy.Process(request, ref reader, null);
                            if (obj != BaseStrategy.SKIP) resultObject.Add((T)obj);
                        }
                    } while (await dbReader.NextResultAsync(cancellationToken).ConfigureAwait(false));
                }
                finally
                {
                    reader.Close();
                    reader.Dispose();
                }

                ExecutePostSelect(request);
                RetrieveOutputParameters(request, session, command, parameterObject);
            }
        }

        /// <summary>
        ///     Execute an update statement asynchronously. Also used for delete statement.
        ///     Return the number of rows effected.
        /// </summary>
        public virtual async Task<int> ExecuteUpdateAsync(ISqlMapSession session, object parameterObject, CancellationToken cancellationToken = default)
        {
            await session.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);
            PreparedCommand.Create(request, session, Statement, parameterObject);

            int rows;
            using (var command = request.IDbCommand)
            {
                var dbCommand = UnwrapDbCommand(command);
                rows = await dbCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                RetrieveOutputParameters(request, session, command, parameterObject);
            }

            RaiseExecuteEvent();
            return rows;
        }

        /// <summary>
        ///     Execute an insert statement asynchronously.
        /// </summary>
        public virtual async Task<object> ExecuteInsertAsync(ISqlMapSession session, object parameterObject, CancellationToken cancellationToken = default)
        {
            await session.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

            object generatedKey = null;
            SelectKey selectKeyStatement = null;
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);

            if (Statement is Insert) selectKeyStatement = ((Insert)Statement).SelectKey;

            if (selectKeyStatement != null && !selectKeyStatement.isAfter)
            {
                var mappedStatement = SqlMap.GetMappedStatement(selectKeyStatement.Id);
                generatedKey = await mappedStatement.ExecuteQueryForObjectAsync<object>(session, parameterObject, cancellationToken).ConfigureAwait(false);

                ObjectProbe.SetMemberValue(parameterObject, selectKeyStatement.PropertyName, generatedKey,
                    request.DataExchangeFactory.ObjectFactory,
                    request.DataExchangeFactory.AccessorFactory);
            }

            PreparedCommand.Create(request, session, Statement, parameterObject);
            using (var command = request.IDbCommand)
            {
                var dbCommand = UnwrapDbCommand(command);
                if (Statement is Insert)
                {
                    await dbCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }
                else if (Statement is Procedure && Statement.ResultClass != null &&
                         SqlMap.TypeHandlerFactory.IsSimpleType(Statement.ResultClass))
                {
                    IDataParameter returnValueParameter = command.CreateParameter();
                    returnValueParameter.Direction = ParameterDirection.ReturnValue;
                    command.Parameters.Add(returnValueParameter);

                    await dbCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    generatedKey = returnValueParameter.Value;

                    var typeHandler = SqlMap.TypeHandlerFactory.GetTypeHandler(Statement.ResultClass);
                    generatedKey = typeHandler.GetDataBaseValue(generatedKey, Statement.ResultClass);
                }
                else
                {
                    generatedKey = await dbCommand.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                    if (Statement.ResultClass != null &&
                        SqlMap.TypeHandlerFactory.IsSimpleType(Statement.ResultClass))
                    {
                        var typeHandler = SqlMap.TypeHandlerFactory.GetTypeHandler(Statement.ResultClass);
                        generatedKey = typeHandler.GetDataBaseValue(generatedKey, Statement.ResultClass);
                    }
                }

                if (selectKeyStatement != null && selectKeyStatement.isAfter)
                {
                    if (!TryReadGeneratedKey(session, command, selectKeyStatement, out generatedKey))
                    {
                        var mappedStatement = SqlMap.GetMappedStatement(selectKeyStatement.Id);
                        generatedKey = await mappedStatement.ExecuteQueryForObjectAsync<object>(session, parameterObject, cancellationToken).ConfigureAwait(false);
                    }

                    ObjectProbe.SetMemberValue(parameterObject, selectKeyStatement.PropertyName, generatedKey,
                        request.DataExchangeFactory.ObjectFactory,
                        request.DataExchangeFactory.AccessorFactory);
                }

                RetrieveOutputParameters(request, session, command, parameterObject);
            }

            RaiseExecuteEvent();
            return generatedKey;
        }

        /// <summary>
        ///     Executes the SQL and returns all rows selected in a dictionary asynchronously.
        /// </summary>
        public virtual Task<IDictionary<K, V>> ExecuteQueryForDictionaryAsync<K, V>(ISqlMapSession session, object parameterObject, string keyProperty, string valueProperty, CancellationToken cancellationToken = default)
        {
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);
            PreparedCommand.Create(request, session, Statement, parameterObject);
            return RunQueryForDictionaryAsync<K, V>(request, session, parameterObject, keyProperty, valueProperty, null, cancellationToken);
        }

        /// <summary>
        ///     Executes the SQL and returns all rows selected in a dictionary, using a row delegate.
        /// </summary>
        public virtual Task<IDictionary<K, V>> ExecuteQueryForDictionaryAsync<K, V>(ISqlMapSession session, object parameterObject, string keyProperty, string valueProperty, DictionaryRowDelegate<K, V> rowDelegate, CancellationToken cancellationToken = default)
        {
            if (rowDelegate == null) throw new DataMapperException("A null DictionaryRowDelegate was passed to QueryForDictionary.");
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);
            PreparedCommand.Create(request, session, Statement, parameterObject);
            return RunQueryForDictionaryAsync(request, session, parameterObject, keyProperty, valueProperty, rowDelegate, cancellationToken);
        }

        internal async Task<IDictionary<K, V>> RunQueryForDictionaryAsync<K, V>(RequestScope request, ISqlMapSession session, object parameterObject, string keyProperty, string valueProperty, DictionaryRowDelegate<K, V> rowDelegate, CancellationToken cancellationToken)
        {
            await session.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

            IDictionary<K, V> map = new Dictionary<K, V>();

            using (var command = request.IDbCommand)
            {
                request.MoveNextResultMap();
                var dbCommand = UnwrapDbCommand(command);
                var dbReader = await dbCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                IDataReader reader = new Commands.DataReaderDecorator(dbReader, request);
                try
                {
                    if (rowDelegate == null)
                        while (await dbReader.ReadAsync(cancellationToken).ConfigureAwait(false))
                        {
                            var obj = _resultStrategy.Process(request, ref reader, null);
                            var key = (K)ObjectProbe.GetMemberValue(obj, keyProperty, request.DataExchangeFactory.AccessorFactory);
                            var value = valueProperty != null
                                ? (V)ObjectProbe.GetMemberValue(obj, valueProperty, request.DataExchangeFactory.AccessorFactory)
                                : (V)obj;
                            map.Add(key, value);
                        }
                    else
                        while (await dbReader.ReadAsync(cancellationToken).ConfigureAwait(false))
                        {
                            var obj = _resultStrategy.Process(request, ref reader, null);
                            var key = (K)ObjectProbe.GetMemberValue(obj, keyProperty, request.DataExchangeFactory.AccessorFactory);
                            var value = valueProperty != null
                                ? (V)ObjectProbe.GetMemberValue(obj, valueProperty, request.DataExchangeFactory.AccessorFactory)
                                : (V)obj;
                            rowDelegate(key, value, parameterObject, map);
                        }
                }
                finally
                {
                    reader.Close();
                    reader.Dispose();
                }

                ExecutePostSelect(request);
            }

            return map;
        }

        /// <summary>
        ///     Runs a query with a custom object that gets a chance to deal with each row as it is processed.
        /// </summary>
        public virtual Task<IList<T>> ExecuteQueryForRowDelegateAsync<T>(ISqlMapSession session, object parameterObject, RowDelegate<T> rowDelegate, CancellationToken cancellationToken = default)
        {
            if (rowDelegate == null) throw new DataMapperException("A null RowDelegate was passed to QueryForRowDelegate.");
            var request = Statement.Sql.GetRequestScope(this, parameterObject, session);
            PreparedCommand.Create(request, session, Statement, parameterObject);
            return RunQueryForRowDelegateAsync(request, session, parameterObject, rowDelegate, cancellationToken);
        }

        internal async Task<IList<T>> RunQueryForRowDelegateAsync<T>(RequestScope request, ISqlMapSession session, object parameterObject, RowDelegate<T> rowDelegate, CancellationToken cancellationToken)
        {
            await session.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

            IList<T> list;

            using (var command = request.IDbCommand)
            {
                if (Statement.ListClass == null)
                    list = new List<T>();
                else
                    list = Statement.CreateInstanceOfGenericListClass<T>();

                var dbCommand = UnwrapDbCommand(command);
                var dbReader = await dbCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                IDataReader reader = new Commands.DataReaderDecorator(dbReader, request);
                try
                {
                    do
                    {
                        request.MoveNextResultMap();
                        while (await dbReader.ReadAsync(cancellationToken).ConfigureAwait(false))
                        {
                            var obj = (T)_resultStrategy.Process(request, ref reader, null);
                            rowDelegate(obj, parameterObject, list);
                        }
                    } while (await dbReader.NextResultAsync(cancellationToken).ConfigureAwait(false));
                }
                finally
                {
                    reader.Close();
                    reader.Dispose();
                }

                ExecutePostSelect(request);
                RetrieveOutputParameters(request, session, command, parameterObject);
            }

            return list;
        }
        #endregion

        /// <summary>
        ///     Executes the <see cref="PostBindind" />.
        /// </summary>
        /// <param name="request">The current <see cref="RequestScope" />.</param>
        private void ExecutePostSelect(RequestScope request)
        {
            while (request.QueueSelect.Count > 0)
            {
                var postSelect = request.QueueSelect.Dequeue() as PostBindind;

                PostSelectStrategyFactory.Get(postSelect.Method).Execute(postSelect, request);
            }
        }


        /// <summary>
        ///     Raise an event ExecuteEventArgs
        ///     (Used when a query is executed)
        /// </summary>
        private void RaiseExecuteEvent()
        {
            var e = new ExecuteEventArgs();
            e.StatementName = Statement.Id;
            if (Execute != null) Execute(this, e);
        }

        /// <summary>
        ///     ToString implementation.
        /// </summary>
        /// <returns>A string that describes the MappedStatement</returns>
        public override string ToString()
        {
            var buffer = new StringBuilder();
            buffer.Append("\tMappedStatement: " + Id);
            buffer.Append(Environment.NewLine);
            if (Statement.ParameterMap != null) buffer.Append(Statement.ParameterMap.Id);

            return buffer.ToString();
        }
        #endregion
    }
}