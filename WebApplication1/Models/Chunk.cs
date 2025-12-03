// Copyright (c) Microsoft. All rights reserved.

namespace WebApplication1.Models;

public class Chunk
{
    public string Id { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public int SourcePage { get; set; } = 0;
    public string SourceFile { get; set; } = string.Empty;
    public float[] Embedding { get; set; } = [];
}
