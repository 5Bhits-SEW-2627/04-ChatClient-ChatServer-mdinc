
using NUnit.Framework;

public class ChatMessageFormatterTests
{
    [Test]
    public void Format_IncludesUsernameAndMessage()
    {
        // Arrange
        string username = "Anna";
        string message = "Hallo";

        // Act
        string result = ChatMessageFormatter.Format(username, message);

        // Assert
        Assert.That(result, Is.EqualTo("[Anna]: Hallo"));
    }
}
