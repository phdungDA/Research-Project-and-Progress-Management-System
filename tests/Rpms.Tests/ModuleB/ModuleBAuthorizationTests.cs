using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Rpms.Domain;
using Rpms.Domain.Enums;
using Rpms.Tests.Infrastructure;
using Rpms.Tests.Reviews;

namespace Rpms.Tests.ModuleB;

/// <summary>401 and 403 for every endpoint of module B, with the roles of the SRS 4.4 matrix written out here.</summary>
public class ModuleBAuthorizationTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private const string Res = Roles.Researcher;
    private const string Pi = Roles.PrincipalInvestigator;
    private const string Rev = Roles.Reviewer;
    private const string Ro = Roles.ResearchOffice;
    private const string Com = Roles.Committee;
    private const string Adm = Roles.Admin;

    private static readonly string[] Everyone = [Res, Pi, Rev, Ro, Com, Adm];

    /// <summary><c>{p}</c> is an existing proposal, so that record checks answer 403 and not 404.</summary>
    private static readonly (string Method, string Url, string[] Allowed)[] Endpoints =
    [
        ("GET", "organisations", Everyone),
        ("POST", "organisations", [Ro, Adm]),
        ("PUT", "organisations/1", [Ro, Adm]),
        ("GET", "researchers", [Res, Pi, Ro, Adm]),
        ("GET", "researchers/1", [Res, Pi, Ro, Adm]),
        ("POST", "researchers", [Ro, Adm]),
        ("PUT", "researchers/1", [Ro, Adm]),
        ("GET", "reviewers", [Res, Pi, Ro, Adm]),
        ("POST", "reviewers", [Ro, Adm]),
        ("POST", "proposals/{p}/reviewers", [Ro]),
        ("GET", "reviews", [Pi, Rev, Ro, Com]),
        ("GET", "reviews/1", [Pi, Rev, Ro, Com]),
        ("POST", "reviews/1/accept", [Rev]),
        ("PUT", "reviews/1/scores", [Rev]),
        ("POST", "reviews/1/submit", [Rev]),
        ("POST", "reviews/1/decline", [Rev]),
        ("GET", "proposals/{p}/decisions", [Pi, Ro, Com, Adm]),
        ("POST", "proposals/{p}/decisions", [Com]),
        ("GET", "projects", [Res, Pi, Ro, Com, Adm]),
        ("GET", "projects/1", [Res, Pi, Ro, Com, Adm]),
        ("POST", "projects/1/evaluation", [Com]),
        ("PATCH", "projects/1/close", [Ro]),
        ("PATCH", "projects/1/cancel", [Ro]),
    ];

    private static HttpRequestMessage Request(string method, string url) => new(new HttpMethod(method), $"/api/v1/{url}")
    {
        Content = method == "GET" ? null : JsonContent.Create(new { }),
    };

    [Fact]
    public async Task Every_endpoint_refuses_a_caller_without_a_token()
    {
        var anonymous = factory.CreateClient();

        foreach (var (method, url, _) in Endpoints)
        {
            var response = await anonymous.SendAsync(Request(method, url.Replace("{p}", "1")));
            Assert.Equal((method, url, HttpStatusCode.Unauthorized), (method, url, response.StatusCode));
        }
    }

    [Fact]
    public async Task Every_endpoint_refuses_the_roles_outside_the_matrix()
    {
        var world = new ModuleBWorld(factory);
        var unit = await world.UnitAsync();
        var pi = await world.AccountAsync(Pi, unit);
        var (callId, _) = await world.CallAsync();
        var proposalId = await world.ProposalAsync(callId, unit, pi.ResearcherId, ProposalStatus.UnderReview);

        foreach (var role in Everyone)
        {
            // None of these accounts has any link to the proposal.
            var client = (await world.AccountAsync(role)).Client;
            foreach (var (method, url, allowed) in Endpoints.Where(e => !e.Allowed.Contains(role)))
            {
                var response = await client.SendAsync(Request(method, url.Replace("{p}", $"{proposalId}")));
                Assert.Equal((role, method, url, HttpStatusCode.Forbidden), (role, method, url, response.StatusCode));
            }
        }
    }

    [Fact]
    public void The_table_covers_every_action_of_the_module_B_controllers()
    {
        string[] controllers = ["Organisations", "Researchers", "Reviews", "Decisions", "Projects"];
        _ = factory.CreateClient();

        var actions = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Count(e => controllers.Contains(e.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerName));

        Assert.Equal(Endpoints.Length, actions);
    }
}
