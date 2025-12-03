// Copyright (c) Microsoft. All rights reserved.

namespace WebApplication1.Models;

public readonly record struct PageDetail(
    int Index,
    int Offset,
    string Text);
