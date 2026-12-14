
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

    [Test]
    public void Format_WithServerUsername_ReturnsCorrectText()
    {
        // Arrange
        string username = "Server";
        string message = "Wartung ab 10 Uhr";

        // Act
        string result = ChatMessageFormatter.Format(username, message);

        // Assert
        Assert.That(result, Is.EqualTo("[Server]: Wartung ab 10 Uhr"));
    }

    [Test]
    public void Format_WithColonInMessage_ReturnsCorrectText()
    {
        // Arrange
        string username = "Emil";
        string message = "Status: bereit";

        // Act
        string result = ChatMessageFormatter.Format(username, message);

        // Assert
        Assert.That(result, Is.EqualTo("[Emil]: Status: bereit"));
    }
}
