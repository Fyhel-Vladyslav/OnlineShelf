using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OutfitNetworkService.src.OutfitNetworkService.Host.Services.PenaltyCalculator;
using OutfitNetworkService.src.OutfitNetworkService.Repository.EfCore.Entities;

namespace OutfitNetworkService.Tests;

/// <summary>Перевіряє правило кольорів на списку пар зі справжнього appsettings.json сервісу.</summary>
public class ColorClashPenaltyRuleTests
{
    [Theory]
    [InlineData("Червоний", "Зелений", 0.0)]
    [InlineData("Зелений", "Червоний", 0.0)]
    [InlineData("червоний", "ЗЕЛЕНИЙ", 0.0)]
    [InlineData("Червоний", "Синій", 1.0)]
    [InlineData("Білий", "Чорний", 1.0)]
    public void Configured_pairs_decide_the_penalty(string topColor, string bottomColor, double expected)
    {
        var graph = OutfitGraph.CreateComplete([Item("top", topColor), Item("bottom", bottomColor)]);

        Assert.Equal(expected, Rule().Evaluate(graph));
    }

    [Fact]
    public void Second_color_of_an_item_is_checked_too()
    {
        var graph = OutfitGraph.CreateComplete([Item("top", "Білий", "Червоний"), Item("bottom", "Зелений")]);

        Assert.Equal(0.0, Rule().Evaluate(graph));
    }

    [Fact]
    public void Both_colors_within_one_item_are_not_a_clash()
    {
        var graph = OutfitGraph.CreateComplete([Item("top", "Червоний", "Зелений"), Item("bottom", "Чорний")]);

        Assert.Equal(1.0, Rule().Evaluate(graph));
    }

    private static ColorClashPenaltyRule Rule()
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../appsettings.json"));
        var configuration = new ConfigurationBuilder().AddJsonFile(path).Build();
        var services = new ServiceCollection();
        services.Configure<PenaltyRulesOptions>(configuration.GetSection("PenaltyRules"));

        return new ColorClashPenaltyRule(
            services.BuildServiceProvider().GetRequiredService<IOptionsMonitor<PenaltyRulesOptions>>());
    }

    private static ItemNode Item(string id, string main, string? second = null) => new()
    {
        ItemId = id,
        AttributeType = 0,
        IsVirtual = false,
        FeatureVector = [],
        AttributeColorMain = main,
        AttributeColorSecond = second ?? main,
        AttributeSeason = 0,
        AttributePattern = 0,
        AttributeMatterial = 0,
    };
}
