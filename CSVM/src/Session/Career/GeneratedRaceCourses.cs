using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using CSVM.Flight.Modes;
using CSVM.Mech3.Generated;

namespace CSVM.Session.Career;

/// <summary>
/// The courses over generated worlds a career may race, each by its folder (<see cref="GeneratedWorld.ParseCourseFolder"/>)
/// and name, as <c>CourseLibrary.GeneratedCourses</c> lists them. The launch sets them once (<see cref="Set"/>). A unit
/// test scopes its own (<see cref="With"/>), which only its own flow sees, so parallel tests never share a list.
/// </summary>
public static class GeneratedRaceCourses
{
    private static readonly AsyncLocal<IReadOnlyList<(string Folder, string Name)>?> Scoped = new();
    private static IReadOnlyList<(string Folder, string Name)> _set = Array.Empty<(string, string)>();

    /// <summary>Every listed course, in folder then name order, so a board's dice draw the same course on every machine.</summary>
    public static IReadOnlyList<(string Folder, string Name)> All => Scoped.Value ?? _set;

    /// <summary>Lists the courses over generated worlds in <paramref name="library"/> for every later board and race.</summary>
    public static void Set(CourseLibrary library) => _set = Ordered(library.GeneratedCourses().Select(f => (f.Chapter, f.Name)));

    /// <summary>Lists <paramref name="courses"/> for this flow alone until the returned scope is disposed.</summary>
    public static IDisposable With(IEnumerable<(string Folder, string Name)> courses)
    {
        Scoped.Value = Ordered(courses);
        return new Scope();
    }

    /// <summary>The generated worlds a port of <paramref name="biome"/> may race on, one per world, in <see cref="All"/>'s order.</summary>
    public static IReadOnlyList<GeneratedStage> WorldsOf(string biome) =>
        All.Select(c => GeneratedWorld.ParseCourseFolder(c.Folder)).OfType<GeneratedStage>().Where(w => w.Biome == biome).Distinct().ToList();

    /// <summary>The courses over <paramref name="world"/> (its grid ignored), in <see cref="All"/>'s order.</summary>
    public static IReadOnlyList<(string Folder, string Name)> On(GeneratedStage world) =>
        All.Where(c => GeneratedWorld.ParseCourseFolder(c.Folder) is { } w && w == world with { Grid = null }).ToList();

    private static IReadOnlyList<(string Folder, string Name)> Ordered(IEnumerable<(string Folder, string Name)> courses) =>
        courses.OrderBy(c => c.Folder, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();

    private sealed class Scope : IDisposable
    {
        public void Dispose() => Scoped.Value = null;
    }
}
