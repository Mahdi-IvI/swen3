using Bll.@new.Exceptions;
using Dal;
using Models;

namespace Bll.@new;

public class FolderService(IFolderRepository folderRepository) : IFolderService
{
    // Legt einen Ordner an, nachdem geprüft wurde, ob sein übergeordneter Ordner gültig ist.
    public async Task<Folder> InsertFolderAsync(string username, Folder newFolder)
    {
        newFolder.Username = username;
        await ValidateParentAsync(username, newFolder.ContainingFolder);
        try
        {
            await folderRepository.InsertFolderAsync(username, newFolder);
        }
        catch (DuplicateKeyException e)
        {
            throw new FolderAlreadyExistsException(
                $"Folder with ID '{newFolder.Id}' already exists for user '{username}'.",
                e);
        }

        return newFolder;
    }

    // Listet nur die Ordner des angegebenen Benutzers.
    public Task<IEnumerable<Folder>> GetAllFoldersAsync(string username)
    {
        return folderRepository.GetAllFoldersAsync(username);
    }

    // Liefert einen Ordner nur dann, wenn er diesem Benutzer gehört.
    public async Task<Folder> GetFolderByIdAsync(string username, int folderId)
    {
        return await folderRepository.GetFolderByIdAsync(username, folderId)
               ?? throw new FolderNotFoundException(
                   $"Folder with ID '{folderId}' not found for user '{username}'.");
    }

    // Aktualisiert einen Ordner und validiert seine neue Position in der Ordnerhierarchie.
    public async Task<Folder> UpdateFolderAsync(string username, Folder folder)
    {
        folder.Username = username;
        await ValidateParentAsync(username, folder.ContainingFolder, folder.Id);

        try
        {
            await folderRepository.UpdateFolderAsync(username, folder);
        }
        catch (KeyNotFoundException e)
        {
            throw new FolderNotFoundException($"Folder with ID '{folder.Id}' not found for user '{username}'.",
                e);
        }

        return folder;
    }

    // Löscht einen Ordner oder meldet, dass er für diesen Benutzer nicht gefunden wurde.
    public async Task RemoveFolderAsync(string username, int folderId)
    {
        if (!await folderRepository.DeleteFolderAsync(username, folderId))
        {
            throw new FolderNotFoundException($"Folder with ID '{folderId}' not found for user '{username}'.");
        }
    }

    // Geht die Elternkette hoch und verhindert fehlende Eltern sowie Ordner-Schleifen.
    private async Task ValidateParentAsync(string username, int? parentId, int? folderId = null)
    {
        var visited = new HashSet<int>();
        while (parentId is int id)
        {
            if (id == folderId || !visited.Add(id))
            {
                throw new ArgumentException("A folder cannot be placed inside itself or one of its descendants.");
            }

            var parent = await folderRepository.GetFolderByIdAsync(username, id)
                         ?? throw new FolderNotFoundException(
                             $"Parent folder with ID '{id}' not found for user '{username}'.");
            parentId = parent.ContainingFolder;
        }
    }
}
