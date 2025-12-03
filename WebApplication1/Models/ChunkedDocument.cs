// Copyright (c) Microsoft. All rights reserved.

namespace WebApplication1.Models;
public  class ChunkedDocument
{
    public DocumentMetadata Metadata { get; set; } = new();
	public List<Chunk> Chunks { get; set; } = [];
	// passing dynamics around as json strings to avoid serialization issues
	// between functions and durable tasks
	public List<dynamic> TabularData { get; set; } = [];
}
