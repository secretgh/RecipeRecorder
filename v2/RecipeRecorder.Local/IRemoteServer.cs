using RecipeRecorder.Application.Interfaces;

namespace RecipeRecorder.Local;

/// <summary>
/// The API server as the sync engine sees it. In the app it is backed by HTTP clients that read the
/// sync server URL from <see cref="IApiSettings"/>. Tests back it with a second database.
/// </summary>
public interface IRemoteServer
{
    IRecipeService Recipes { get; }
    IRecipeBookService Books { get; }
}

/// <summary>Plain holder used by hosts and tests.</summary>
public class RemoteServer : IRemoteServer
{
    public RemoteServer(IRecipeService recipes, IRecipeBookService books)
    {
        Recipes = recipes;
        Books = books;
    }

    public IRecipeService Recipes { get; }
    public IRecipeBookService Books { get; }
}
