### Features

- Authors: Search the author list by name.
- Series: Search the series list by name.
- Books: Support for CBZ and CB7 formats with or without ComicInfo.xml. 
- Reader: Support for highlights and notes.

### Improvements

- Authors, Series, Collections: The tables are now scrollable instead of the whole page.
- Books: Import and export tags and contributor credits from ebook metadata, not just the main author.
- Books: Book details now include volume and reading direction.
- Collections: You can now search within each item list when creating or editing a smart collection.
- UI: Most if not all text is now translated to Spanish.

### Fixes

- Books: Adding an author or series while editing a book now saves correctly.
- Books: Long tag lists now wrap instead of overflowing the book details page.

<hr/>

### About CBZ and CB7 formats

These obviously don't carry any metadata by themselves, but they can include a ComicInfo.xml file that contains metadata. BookHeaven will read this file if present and use it to populate the metadata. 

If you have a CBZ or CB7 file without a ComicInfo.xml file, you can still edit the book's metadata manually in BookHeaven, and the changes will be saved back into a ComicInfo.xml file that will be created inside the archive.

### Why not CBR?

CBR files are RAR archives, which are proprietary and you should avoid using them if possible. CBZ and CB7 are ZIP and 7z archives respectively, which are open formats.