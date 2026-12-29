using BookHeaven.Core;
using BookHeaven.Core.Features.Authors;
using BookHeaven.Core.Features.Books;
using BookHeaven.Core.Features.BookSeries;
using BookHeaven.Core.Features.Tags;
using BookHeaven.Core.Helpers;
using BookHeaven.EbookManager.Abstractions;
using BookHeaven.EbookManager.Entities;
using BookHeaven.EbookManager.Enums;
using BookHeaven.Server.Features.Files.Abstractions;
using Microsoft.AspNetCore.Components.Forms;

namespace BookHeaven.Server.Features.Files.Services;

public sealed class EbookFileLoader(
	IEbookManagerProvider ebookManagerProvider,
	ISender sender, 
	ILogger<EbookFileLoader> logger)
	: IEbookFileLoader
{
	
	public async Task<Guid?> LoadFromFile(IBrowserFile file)
	{
		Guid? id;
		try
		{
			// The original name is kept because it's the title of books without metadata.
			var tempDirectory = Directory.CreateTempSubdirectory();
			try
			{
				var tempPath = Path.Combine(tempDirectory.FullName, Path.GetFileName(file.Name));
				await using (var fileStream = File.Create(tempPath))
				{
					await file.OpenReadStream(maxAllowedSize: 300 * 1024 * 1024).CopyToAsync(fileStream);
				}

				id = await LoadFromFilePath(tempPath);
			}
			finally
			{
				tempDirectory.Delete(true);
			}
		}
		catch (Exception e)
		{
			logger.LogError(e, "Failed to load book from file");
			id = null;
		}
			
		return id;
	}

	public async Task<Guid?> LoadFromFilePath(string path)
	{
		Guid? authorId = null;
		Guid? seriesId = null;
		
		var extension = Path.GetExtension(path).ToLowerInvariant();
		if (!CoreGlobals.SupportedFormats.Contains(extension))
		{
			logger.LogWarning("Unsupported file extension: {Extension}", extension);
			return null;
		}
		
		var fileHash = await FileHelpers.GetPartialMd5HashAsync(path);
		if(string.IsNullOrEmpty(fileHash))
		{
			logger.LogError("Failed to compute file hash for book");
			return null;
		}
		
		var getBook = await sender.Send(new GetBook.Query { Hash = fileHash });
		if (getBook.IsSuccess)
		{
			logger.LogWarning("Book '{Path}' already exists in the database, ignoring", path);
			return null;
		}
		
		var ebookReader = ebookManagerProvider.GetReader((Format)EnumExtensions.GetFormatByExtension(extension));
			
		var ebook = await ebookReader.ReadMetadataAsync(path);
		
		var authorCache = new Dictionary<string, Author>(StringComparer.OrdinalIgnoreCase);
		var primaryAuthor = await GetOrCreateAuthor(ebook.Author, authorCache);
		if (primaryAuthor is null)
		{
			return null;
		}
		authorId = primaryAuthor.AuthorId;

		List<BookCredit> credits = [];
		foreach (var creator in ebook.Creators)
		{
			if (string.IsNullOrWhiteSpace(creator.Name)) continue;

			var creditAuthor = await GetOrCreateAuthor(creator.Name, authorCache);
			if (creditAuthor is null)
			{
				return null;
			}

			credits.Add(new BookCredit
			{
				AuthorId = creditAuthor.AuthorId,
				Author = creditAuthor,
				Role = creator.Role
			});
		}
			
		if (!string.IsNullOrWhiteSpace(ebook.Series))
		{
			var getSeries = await sender.Send(new GetSeries.Query(null, ebook.Series));
			if (getSeries.IsFailure)
			{
				var createSeries = await sender.Send(new CreateSeries.Command(ebook.Series));
				if (createSeries.IsFailure)
				{
					logger.LogError("Failed to create series '{Series}': {Description}", ebook.Series, createSeries.Error.Description);
					return null;
				}
				seriesId = createSeries.Value.SeriesId;
			}
			else
			{
				seriesId = getSeries.Value.SeriesId;
			}
		}
		var isbnIdentifiers = ebook.Identifiers.Where(x => x.Scheme == "ISBN").ToList();
			
		var newBook = new Book
		{
			Title = ebook.Title,
			Description = ebook.Synopsis,
			PublishedDate = ebook.PublishDate != null && DateTime.TryParse(ebook.PublishDate, out var pubDate) ? pubDate : null,
			Publisher = ebook.Publisher,
			Language = ebook.Language,
			AuthorId = authorId,
			SeriesId = seriesId,
			Volume = ebook.Volume,
			SeriesIndex = ebook.SeriesIndex,
			ISBN10 = isbnIdentifiers.FirstOrDefault(x => x.Value.Length == 10)?.Value.Split(":").Last(),
			ISBN13 = isbnIdentifiers.FirstOrDefault(x => x.Value.Length == 13)?.Value.Split(":").Last(),
			ASIN = ebook.Identifiers.FirstOrDefault(x => x.Scheme == "ASIN")?.Value.Split(":").Last(),
			UUID = ebook.Identifiers.FirstOrDefault(x => x.Scheme == "UUID")?.Value.Split(":").Last(),
			Format = (EbookFormat)ebook.Format,
			ReadingDirection = (BookHeaven.Core.Enums.ReadingDirection)ebook.ReadingDirection,
			FileHash = fileHash,
			Credits = credits
		};

		await ApplyImportTags(newBook, ebook.Tags);

		var tempCoverPath = await GenerateCoverFile(ebook.Cover);
		
		// Done after hashing so importing the original file again is still detected as a duplicate.
		if (ebook.IsMissingMetadataFile)
		{
			await CreateMetadataFile(path, ebook);
		}
		
		var createBook = await sender.Send(new AddBook.Command(newBook, tempCoverPath, path));
		if (createBook.IsFailure)
		{
			return null;
		}
		
		// Cleanup temp cover file
		if (File.Exists(tempCoverPath))
		{
			File.Delete(tempCoverPath);
		}
			
		return createBook.Value;
	}

	private async Task CreateMetadataFile(string path, Ebook ebook)
	{
		var writer = ebookManagerProvider.GetWriter(ebook.Format);
		if (writer is null) return;
		try
		{
			await writer.ReplaceMetadataAsync(path, ebook);
		}
		catch (Exception e)
		{
			logger.LogWarning(e, "Failed to add the metadata file to '{Path}', importing it without one", path);
		}
	}

	private async Task<Author?> GetOrCreateAuthor(string name, Dictionary<string, Author> cache)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return null;
		}

		if (cache.TryGetValue(name, out var cachedAuthor))
		{
			return cachedAuthor;
		}

		var getAuthor = await sender.Send(new GetAuthor.Query(new GetAuthor.Filter { Name = name }));
		Author author;
		if (getAuthor.IsFailure)
		{
			var createAuthor = await sender.Send(new CreateAuthor.Command(name));
			if (createAuthor.IsFailure)
			{
				logger.LogError("Failed to create author '{Author}': {Description}", name, createAuthor.Error.Description);
				return null;
			}
			author = createAuthor.Value;
		}
		else
		{
			author = getAuthor.Value;
		}

		cache[name] = author;
		return author;
	}

	private async Task ApplyImportTags(Book book, IReadOnlyList<string> tagNames)
	{
		if (tagNames.Count == 0) return;

		var allTags = await sender.Send(new GetAllTags.Query());
		if (allTags.IsFailure)
		{
			logger.LogWarning("Failed to load existing tags, importing tags anyway");
		}

		var tagLookup = allTags.IsSuccess
			? allTags.Value.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase)
			: new Dictionary<string, Tag>(StringComparer.OrdinalIgnoreCase);

		foreach (var tagName in tagNames)
		{
			if (string.IsNullOrWhiteSpace(tagName)) continue;

			if (!tagLookup.TryGetValue(tagName, out var tag))
			{
				tag = new Tag { Name = tagName };
				tagLookup.Add(tagName, tag);
			}

			book.Tags.Add(tag);
		}
	}

	private static async Task<string> GenerateCoverFile(byte[]? image)
	{
		if (image == null) return string.Empty;
		var dest = Path.GetTempFileName();
		var dir = Path.GetDirectoryName(dest);
		if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
		await File.WriteAllBytesAsync(dest, image);
		return dest;
	}
}