using NotificationService.Email;

namespace NotificationService.Tests.Email;

public sealed class SimulatedEmailSenderTests
{
    [Theory]
    [InlineData("ana@exemplo.com", "a***@exemplo.com")]
    [InlineData("x@y.com", "x***@y.com")]
    [InlineData("sem-arroba", "***")]
    [InlineData("@exemplo.com", "***")]
    public void MaskEmail_KeepsOnlyFirstLetterAndDomain(string email, string expected)
    {
        Assert.Equal(expected, SimulatedEmailSender.MaskEmail(email));
    }
}
