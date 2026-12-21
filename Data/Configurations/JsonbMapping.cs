using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace YMo_BE.Data.Configurations;

internal static class JsonbMapping
{
    private static readonly JsonSerializerOptions Options = new();
    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
    private static T Deserialize<T>(string value) => JsonSerializer.Deserialize<T>(value, Options)!;

    public static PropertyBuilder<T> Jsonb<T>(this PropertyBuilder<T> property)
    {
        property.HasColumnType("jsonb").HasConversion(new ValueConverter<T, string>(
            value => Serialize(value), value => Deserialize<T>(value)));
        property.Metadata.SetValueComparer(new ValueComparer<T>(
            (left, right) => Serialize(left) == Serialize(right),
            value => Serialize(value).GetHashCode(),
            value => Deserialize<T>(Serialize(value))));
        return property;
    }
}
