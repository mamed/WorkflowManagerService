using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Behaviors;

/// <summary>
/// Enforces the permission and the tenant of every request that declares one.
/// </summary>
public sealed class AuthorizationBehavior<TRequest, TResponse>(
    IAclEvaluator aclEvaluator,
    IActorContext actorContext)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public int Order => 30;

    public async Task<TResponse> HandleAsync(
        TRequest request,
        RequestHandlerDelegate<TRequest, TResponse> next,
        CancellationToken cancellationToken)
    {
        if (request is not IAuthorizableRequest authorizable)
        {
            return await next(cancellationToken);
        }

        var actorId = actorContext.UserId;
        if (string.IsNullOrWhiteSpace(actorId))
        {
            throw new AuthorizationDeniedException(
                authorizable.RequiredPermission,
                authorizable.ResourceType,
                authorizable.ResourceId);
        }

        // Tenant isolation: the actor must belong to the tenant that owns the resource.
        // A caller without a tenant belongs to none of them, so it may not reach any.
        if (string.IsNullOrWhiteSpace(actorContext.TenantId))
        {
            throw new AuthorizationDeniedException(
                authorizable.RequiredPermission,
                authorizable.ResourceType,
                authorizable.ResourceId);
        }

        if (!string.Equals(actorContext.TenantId, authorizable.TenantId, StringComparison.Ordinal))
        {
            throw new AuthorizationDeniedException(
                authorizable.RequiredPermission,
                authorizable.ResourceType,
                authorizable.ResourceId);
        }

        var decision = await aclEvaluator.EvaluateAsync(
            new PermissionRequest
            {
                UserId = actorId,
                TenantId = authorizable.TenantId,
                PermissionKey = PermissionKey.Create(authorizable.RequiredPermission),
                Scope = authorizable.Scope,
                ResourceType = authorizable.ResourceType,
                ResourceId = authorizable.ResourceId,
            },
            cancellationToken);

        if (!decision.IsAllowed)
        {
            throw new AuthorizationDeniedException(
                authorizable.RequiredPermission,
                authorizable.ResourceType,
                authorizable.ResourceId);
        }

        return await next(cancellationToken);
    }
}
