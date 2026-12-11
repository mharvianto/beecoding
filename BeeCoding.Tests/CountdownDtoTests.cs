using BeeCoding.Models;
using BeeCoding.Services;
using Xunit;

namespace BeeCoding.Tests;

public class CountdownDtoTests
{
    static Problem In(ProblemGroup? g) => new() { Slug = "p", Title = "P", Group = g, TestCases = new() };

    [Fact]
    public void A_student_gets_the_close_time_only_while_it_is_still_ahead_and_the_session_is_not_archived()
    {
        var closes = DateTime.UtcNow.AddMinutes(30);
        Assert.Equal(closes, Mapping.ToStudentDto(In(new ProblemGroup { ClosesAt = closes })).ClosesAt);
        Assert.Null(Mapping.ToStudentDto(In(new ProblemGroup { ClosesAt = closes }), null, closed: true).ClosesAt);
        Assert.Null(Mapping.ToStudentDto(In(new ProblemGroup { ClosesAt = closes, Archived = true })).ClosesAt);
        Assert.Null(Mapping.ToStudentDto(In(new ProblemGroup())).ClosesAt);
        Assert.Null(Mapping.ToStudentDto(In(null)).ClosesAt);
        Assert.InRange(Mapping.ToStudentDto(In(null)).ServerNow!.Value, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(1));
    }
}
