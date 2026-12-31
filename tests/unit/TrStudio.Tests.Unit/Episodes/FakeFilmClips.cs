using NSubstitute;
using NSubstitute.Extensions;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Film.Clips;

namespace TrStudio.Tests.Unit.Episodes;

/// <summary>A stand-in for the maker of film shots: nothing reaches ComfyUI; each request is kept and a small file stands for the clip.</summary>
internal static class FakeFilmClips
{
    public static void Add(IServiceCollection aServices, List<ClipRequest> aMade, Func<string?> aProblem, Func<string?>? aPictureProblem = null)
        => aServices.AddSingleton<FilmClips>(aProvider =>
        {
            var vArguments = typeof(FilmClips).GetConstructors()[0].GetParameters().Select(aParameter => aProvider.GetService(aParameter.ParameterType)).ToArray();
            var vFake = Substitute.ForPartsOf<FilmClips>(vArguments!);
            vFake.Configure().ReadyProblemAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(aProblem()));
            // Only the first picture's files: a TechieRag run makes its talking shots elsewhere (Codex check F1).
            vFake.Configure().ReadyProblemAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
                .Returns(aCall => Task.FromResult(aCall.Arg<bool>() ? aProblem() : (aPictureProblem ?? aProblem)()));
            vFake.Configure().MakeAsync(Arg.Any<ClipRequest>(), Arg.Any<CancellationToken>()).Returns(async aCall =>
            {
                var vRequest = aCall.Arg<ClipRequest>();
                aMade.Add(vRequest);
                await File.WriteAllTextAsync(vRequest.OutputPath, "clip");
                return new ClipResult(vRequest.OutputPath, TimeSpan.FromSeconds(1), null);
            });
            return vFake;
        });
}
