using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Payments.Infrastructure.MySql;

public sealed class MySqlConnectionFactory(IOptions<MySqlOptions> options)
{
    public async Task<MySqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new MySqlConnection(options.Value.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }
}
