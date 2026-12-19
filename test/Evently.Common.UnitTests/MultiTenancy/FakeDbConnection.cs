using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using Evently.Common.Application.Data;

namespace Evently.Common.UnitTests.MultiTenancy;

internal sealed class FakeDbConnectionFactory(DbConnection connection) : IDbConnectionFactory
{
    public ValueTask<DbConnection> OpenConnectionAsync() => new(connection);
}

internal sealed record ExecutedDbCommand(
    string CommandText,
    IReadOnlyDictionary<string, object?> Parameters);

internal sealed class FakeDbConnection : DbConnection
{
    private ConnectionState _state;

    public List<ExecutedDbCommand> ExecutedCommands { get; } = [];

    public Exception? ExceptionToThrowOnExecute { get; set; }

    public bool IsDisposed { get; private set; }

    [AllowNull]
    public override string ConnectionString { get; set; } = string.Empty;

    public override string Database => "evently_test";

    public override string DataSource => "localhost";

    public override string ServerVersion => "17.0";

    public override ConnectionState State => _state;

    public override void ChangeDatabase(string databaseName)
    {
        // Not needed for multi-tenancy session configuration tests.
    }

    public override void Close() => _state = ConnectionState.Closed;

    public override void Open() => _state = ConnectionState.Open;

    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) =>
        throw new NotSupportedException();

    protected override DbCommand CreateDbCommand() => new FakeDbCommand(this);

    protected override void Dispose(bool disposing)
    {
        IsDisposed = true;
        base.Dispose(disposing);
    }

    public override ValueTask DisposeAsync()
    {
        IsDisposed = true;
        return base.DisposeAsync();
    }

    private sealed class FakeDbCommand(FakeDbConnection connection) : DbCommand
    {
        private readonly FakeDbConnection _connection = connection;
        private readonly FakeDbParameterCollection _parameters = new();

        [AllowNull]
        public override string CommandText { get; set; } = string.Empty;

        public override int CommandTimeout { get; set; }

        public override CommandType CommandType { get; set; } = CommandType.Text;

        public override bool DesignTimeVisible { get; set; }

        public override UpdateRowSource UpdatedRowSource { get; set; }

        protected override DbConnection? DbConnection { get; set; } = connection;

        protected override DbParameterCollection DbParameterCollection => _parameters;

        protected override DbTransaction? DbTransaction { get; set; }

        public override void Cancel()
        {
            // Not needed for multi-tenancy session configuration tests.
        }

        public override int ExecuteNonQuery()
        {
            if (_connection.ExceptionToThrowOnExecute is not null)
            {
                throw _connection.ExceptionToThrowOnExecute;
            }

            var capturedParameters = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (DbParameter parameter in _parameters)
            {
                capturedParameters[parameter.ParameterName] = parameter.Value;
            }

            _connection.ExecutedCommands.Add(new ExecutedDbCommand(CommandText, capturedParameters));
            return 0;
        }

        public override Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(ExecuteNonQuery());
        }

        public override object? ExecuteScalar() => null;

        public override void Prepare()
        {
            // Not needed for multi-tenancy session configuration tests.
        }

        protected override DbParameter CreateDbParameter() => new FakeDbParameter();

        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) =>
            throw new NotSupportedException();
    }

    private sealed class FakeDbParameter : DbParameter
    {
        public override DbType DbType { get; set; }

        public override ParameterDirection Direction { get; set; } = ParameterDirection.Input;

        public override bool IsNullable { get; set; }

        [AllowNull]
        public override string ParameterName { get; set; } = string.Empty;

        public override int Size { get; set; }

        [AllowNull]
        public override string SourceColumn { get; set; } = string.Empty;

        public override bool SourceColumnNullMapping { get; set; }

        public override object? Value { get; set; }

        public override void ResetDbType() => DbType = DbType.Object;
    }

    private sealed class FakeDbParameterCollection : DbParameterCollection
    {
        private readonly List<DbParameter> _items = [];

        public override int Count => _items.Count;

        public override object SyncRoot => ((ICollection)_items).SyncRoot;

        public override int Add(object value)
        {
            _items.Add((DbParameter)value);
            return _items.Count - 1;
        }

        public override void AddRange(Array values)
        {
            foreach (object? value in values)
            {
                if (value is DbParameter parameter)
                {
                    _items.Add(parameter);
                }
            }
        }

        public override void Clear() => _items.Clear();

        public override bool Contains(object value) =>
            value is DbParameter parameter && _items.Contains(parameter);

        public override bool Contains(string value) => IndexOf(value) >= 0;

        public override void CopyTo(Array array, int index) =>
            ((ICollection)_items).CopyTo(array, index);

        public override IEnumerator GetEnumerator() => _items.GetEnumerator();

        public override int IndexOf(object value) =>
            value is DbParameter parameter ? _items.IndexOf(parameter) : -1;

        public override int IndexOf(string parameterName) =>
            _items.FindIndex(parameter =>
                string.Equals(parameter.ParameterName, parameterName, StringComparison.Ordinal));

        public override void Insert(int index, object value) =>
            _items.Insert(index, (DbParameter)value);

        public override void Remove(object value)
        {
            if (value is DbParameter parameter)
            {
                _items.Remove(parameter);
            }
        }

        public override void RemoveAt(int index) => _items.RemoveAt(index);

        public override void RemoveAt(string parameterName)
        {
            int index = IndexOf(parameterName);
            if (index >= 0)
            {
                _items.RemoveAt(index);
            }
        }

        protected override DbParameter GetParameter(int index) => _items[index];

        protected override DbParameter GetParameter(string parameterName) =>
            _items[IndexOf(parameterName)];

        protected override void SetParameter(int index, DbParameter value) =>
            _items[index] = value;

        protected override void SetParameter(string parameterName, DbParameter value) =>
            _items[IndexOf(parameterName)] = value;
    }
}
