
public class ChatMessageFormatter
{
    public static string Format(string username, string message)
    {
        return $"[{username}]: {message}";
    }
}
