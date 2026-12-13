using Dapper;
using HelpDesk.Core.Entities;
using HelpDesk.Core.Interfaces;
using Npgsql;

namespace HelpDesk.Data;

public class EquipmentRepository : IEquipmentRepository
{
    private readonly string _connectionString;
    public EquipmentRepository(string connectionString) => _connectionString = connectionString;

    public async Task<Equipment?> GetByIdAsync(int id)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        const string sql = @"SELECT id AS Id, inventory_number AS InventoryNumber, name AS Name, department AS Department, is_deleted AS IsDeleted FROM equipment WHERE id = @Id AND is_deleted = false;";
        return await conn.QueryFirstOrDefaultAsync<Equipment>(sql, new { Id = id });
    }

    public async Task<IEnumerable<Equipment>> GetActiveAsync()
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        const string sql = @"SELECT id AS Id, inventory_number AS InventoryNumber, name AS Name, department AS Department, is_deleted AS IsDeleted FROM equipment WHERE is_deleted = false ORDER BY inventory_number;";
        return await conn.QueryAsync<Equipment>(sql);
    }
}
