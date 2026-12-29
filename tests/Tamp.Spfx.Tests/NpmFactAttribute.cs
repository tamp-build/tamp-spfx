using Tamp;
using Xunit;

namespace Tamp.Spfx.Tests;

/// <summary>A test that needs an npm on <c>PATH</c>. Reported as skipped, with the reason, where there is none.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class NpmFactAttribute : FactAttribute
{
    public NpmFactAttribute()
    {
        if (Tool.TryFromPath("npm") is null)
            Skip = "npm is not on PATH. Install Node.js, which includes npm, to run this test.";
    }
}
