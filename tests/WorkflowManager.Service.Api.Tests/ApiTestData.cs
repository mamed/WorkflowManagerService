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
    public static async Task GrantPermissionAsync(string permissionKey, string tenantId = "tenant-1")
    {
        await using var connection = new NpgsqlConnection(TestDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO workflow_mgr.acls ("Id", "ResourceType", "ResourceId", "TenantId", "Scope", "Inheritance")
            VALUES (gen_random_uuid(), 'Tenant', @tenant, @tenant, 'Tenant', 'Explicit');

            INSERT INTO workflow_mgr.aces ("Id", "AclId", "SubjectType", "SubjectId", "PermissionKey", "Effect", "Precedence")
            SELECT gen_random_uuid(), a."Id", 'User', 'user-1', @permission, 'Allow', 0
            FROM workflow_mgr.acls a
            WHERE a."TenantId" = @tenant AND a."Scope" = 'Tenant'
            ORDER BY a."ResourceId" DESC
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("@tenant", tenantId);
        command.Parameters.AddWithValue("@permission", permissionKey);
        await command.ExecuteNonQueryAsync();
    }
}
