namespace TrStudio.Engine.Domain.ModelSources;

/// <summary>A model search or address look that cannot be answered; the message is shown to the user as it is (REQ-UI-199).</summary>
public class ModelSearchException : Exception
{
    /// <summary>Initialises the exception.</summary>
    /// <param name="aMessage">The plain sentence.</param>
    public ModelSearchException(string aMessage) : base(aMessage)
    {
    }
}
