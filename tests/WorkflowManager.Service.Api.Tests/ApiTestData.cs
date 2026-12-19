using Npgsql;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The data the tests of the service share: the workflow of the engine and the permission
/// of the user of the token.
/// </summary>
public static class ApiTestData
{
    /// <summary>
    /// A workflow of the engine, in the format the service expects. It is the example of
    /// <c>docs/workflow-definition-payload.md</c>.
    /// </summary>
    public const string Payload = """
        {
          "id": "invoice-approval",
          "definitionId": "invoice-approval",
          "createdAt": "2026-12-17T12:00:00+00:00",
          "version": 1,
          "variables": [],
          "inputs": [],
          "outputs": [],
          "outcomes": [],
          "customProperties": {},
          "isReadonly": false,
          "isSystem": false,
          "isLatest": true,
          "isPublished": true,
          "options": { "autoUpdateConsumingWorkflows": false },
          "root": {
            "type": "Elsa.Flowchart",
            "version": 1,
            "start": {
              "type": "Elsa.WriteLine",
              "version": 1,
              "text": {
                "typeName": "String",
                "expression": { "type": "Literal", "value": "The workflow ran." }
              }
            },
            "connections": [],
            "activities": [
              {
                "type": "Elsa.WriteLine",
                "version": 1,
                "text": {
                  "typeName": "String",
                  "expression": { "type": "Literal", "value": "The workflow ran." }
                }
              }
            ],
            "variables": []
          }
        }
        """;

    /// <summary>
    /// Grants a permission to the user of the token, at the tenant scope.
    /// </summary>
    /// <remarks>
    /// The list and its entry are written by one statement. Two statements in one command
    /// are two transactions in PostgreSQL, and the entry could still be uncommitted when
    /// the request that needs it arrives - the request would then be refused, and the
    /// table would be locked for as long as the entry waits.
    /// </remarks>
    public static async Task GrantPermissionAsync(
        string permissionKey,
        string tenantId = "tenant-1",
        string userId = "user-1")
    {
        await using var connection = new NpgsqlConnection(TestDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            WITH granted AS (
                INSERT INTO workflow_mgr.acls ("Id", "ResourceType", "ResourceId", "TenantId", "Scope", "Inheritance")
                VALUES (gen_random_uuid(), 'Tenant', @tenant, @tenant, 'Tenant', 'Explicit')
                RETURNING "Id"
            )
            INSERT INTO workflow_mgr.aces ("Id", "AclId", "SubjectType", "SubjectId", "PermissionKey", "Effect", "Precedence")
            SELECT gen_random_uuid(), granted."Id", 'User', @user, @permission, 'Allow', 0
            FROM granted;
            """;
        command.Parameters.AddWithValue("@tenant", tenantId);
        command.Parameters.AddWithValue("@user", userId);
        command.Parameters.AddWithValue("@permission", permissionKey);
        await command.ExecuteNonQueryAsync();
    }
}
