namespace Fmannotations.Tests;

using System.Linq;
using System.Threading.Tasks;
using Xunit;

/// <summary>
/// Where an enum member name in a predicate is looked for (#42): the annotated assembly, the
/// receiver's closed generic arguments, and qualified names written as any whole-segment suffix of
/// the enum's full name.
/// </summary>
public class EnumResolutionAnalyzerTests
{
    // A library that, like Stateless, is generic over the adopter's state type, plus an enum the
    // annotated code never closes a generic over.
    private const string Library = """
        namespace Lib
        {
            public class Machine<TState>
            {
                public TState Current;
                public TState State;
            }

            public enum CallState { Idle, Ringing }
            public enum State { Off, Ringing }
            public enum Unrelated { None, Some }
        }
        """;

    [Fact]
    public async Task EnumClosingTheBaseTypesGenericArgument_FromAnotherAssembly_Resolves()
    {
        var source = """
            using Fmverify.Annotations;

            [Invariant("Current != CallState.Idle")]
            public class Phone : Lib.Machine<Lib.CallState> { }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(
            source, AnalyzerTestHelper.CompileReference(Library));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task EnumNestedInsideAClosedArgument_Resolves()
    {
        var source = """
            using Fmverify.Annotations;
            using System.Collections.Generic;

            [Invariant("Count >= 0 && CallState.Ringing == 1")]
            public class Log : List<KeyValuePair<int, Lib.CallState>> { }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(
            source, AnalyzerTestHelper.CompileReference(Library));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task MemberAndEnumOfTheSameName_ThroughAClosedBase_Resolves()
    {
        // `State == State.Ringing`: the C# "Color Color" shape. The member wins, and its type is the
        // closed argument, whose constant is read through it.
        var source = """
            using Fmverify.Annotations;

            [Invariant("State == State.Ringing || State == State.Off")]
            public class Phone : Lib.Machine<Lib.State> { }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(
            source, AnalyzerTestHelper.CompileReference(Library));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task EnumFromAReferencedAssembly_NotAGenericArgument_Emits_FMV0003()
    {
        // The gate looks only in the receiver's assembly and its closed arguments, so the analyzer
        // must not accept a name the gate would fail to resolve.
        var source = """
            using Fmverify.Annotations;

            [Invariant("Current != Unrelated.None")]
            public class Phone : Lib.Machine<Lib.CallState> { }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(
            source, AnalyzerTestHelper.CompileReference(Library));

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0003", diag.Id);
        Assert.Equal("Member 'Unrelated' is not defined on type 'Phone'", diag.GetMessage());
    }

    [Fact]
    public async Task ClosedArgumentEnum_WithAMissingMember_Emits_FMV0003()
    {
        var source = """
            using Fmverify.Annotations;

            [Invariant("Current != CallState.Busy")]
            public class Phone : Lib.Machine<Lib.CallState> { }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(
            source, AnalyzerTestHelper.CompileReference(Library));

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0003", diag.Id);
        Assert.Equal("Member 'Busy' is not defined on type 'CallState'", diag.GetMessage());
    }

    [Fact]
    public async Task MemberTypedByATypeParameter_DefersTheEnumToTheGate()
    {
        // On the open generic the enum is the adopter's, unknown until TState is closed. The gate
        // resolves it through the closed argument; the analyzer must not refuse it.
        var source = """
            using Fmverify.Annotations;

            [Invariant("State == State.Ringing")]
            public class StateMachine<TState>
            {
                public TState State;
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task MemberTypedByATypeParameter_LongerPath_StillEmits_FMV0003()
    {
        // Only `Member.Constant` is deferred; a deeper path through a type parameter is not an enum.
        var source = """
            using Fmverify.Annotations;

            [Invariant("State.Ringing.Value == 0")]
            public class StateMachine<TState>
            {
                public TState State;
            }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0003", diag.Id);
        Assert.Equal("Member 'Ringing' is not defined on type 'TState'", diag.GetMessage());
    }

    private const string NestedEnum = """
        namespace MyApp
        {
            public class PhoneCall
            {
                public enum State { Idle, Ringing }
            }
        }
        """;

    [Theory]
    [InlineData("State.Ringing")]
    [InlineData("PhoneCall.State.Ringing")]
    [InlineData("MyApp.PhoneCall.State.Ringing")]
    public async Task NestedEnum_AnyWholeSegmentQualification_Resolves(string constant)
    {
        var source = $$"""
            using Fmverify.Annotations;

            [Invariant("Mode != {{constant}}")]
            public class Phone
            {
                public MyApp.PhoneCall.State Mode;
            }
            """ + NestedEnum;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("Call.State.Ringing")]
    [InlineData("App.PhoneCall.State.Ringing")]
    public async Task PartialSegment_DoesNotMatch_Emits_FMV0003(string constant)
    {
        var source = $$"""
            using Fmverify.Annotations;

            [Invariant("Mode != {{constant}}")]
            public class Phone
            {
                public MyApp.PhoneCall.State Mode;
            }
            """ + NestedEnum;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Equal("FMV0003", Assert.Single(diagnostics).Id);
    }

    private const string OuterAndInnerB = """
        namespace A { public enum B { X, Y } }
        namespace Other.A { public enum B { X, Z } }
        """;

    [Fact]
    public async Task FullName_PicksTheExactEnumOverSuffixMatches()
    {
        var source = """
            using Fmverify.Annotations;

            [Invariant("Mode != A.B.Y")]
            public class Phone
            {
                public A.B Mode;
            }
            """ + OuterAndInnerB;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task SimpleName_SharedByTwoEnums_StillEmits_FMV0008()
    {
        var source = """
            using Fmverify.Annotations;

            [Invariant("Mode != B.X")]
            public class Phone
            {
                public A.B Mode;
            }
            """ + OuterAndInnerB;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        var diag = Assert.Single(diagnostics);
        Assert.Equal("FMV0008", diag.Id);
        Assert.Contains("'A.B' and 'Other.A.B'", diag.GetMessage());
    }

    [Fact]
    public async Task EnumBothInTheAssemblyAndAsAnArgument_IsOneCandidate()
    {
        var source = """
            using Fmverify.Annotations;

            public enum Light { Red, Green }
            public class Box<T> { public T Value; }

            [Invariant("Value != Light.Red")]
            public class Signal : Box<Light> { }
            """;

        var diagnostics = await AnalyzerTestHelper.GetDiagnosticsAsync(source);

        Assert.Empty(diagnostics);
    }
}
