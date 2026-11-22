using System.Numerics;

namespace OutfitOfferService.src.OutfitOfferService.Host.Services.Suggestions;

/// <summary>Векторна математика для ембедингів речей. Скалярний добуток на нормованих векторах дає косинус.</summary>
public static class Vectors
{
    /// <summary>L2-нормований вектор; порожній, якщо вхід порожній або нульовий.</summary>
    public static float[] Normalize(float[] vector)
    {
        if (vector.Length == 0)
        {
            return [];
        }

        var sumSquares = Dot(vector, vector);
        if (sumSquares <= 0)
        {
            return [];
        }

        var scale = 1f / MathF.Sqrt(sumSquares);
        var result = new float[vector.Length];
        for (var i = 0; i < vector.Length; i++)
        {
            result[i] = vector[i] * scale;
        }

        return result;
    }

    /// <summary>Скалярний добуток з SIMD, якщо апаратна підтримка є; інакше звичайний цикл.</summary>
    public static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var n = Math.Min(a.Length, b.Length);
        var i = 0;
        var sum = 0f;

        if (Vector.IsHardwareAccelerated && n >= Vector<float>.Count)
        {
            var width = Vector<float>.Count;
            var acc = Vector<float>.Zero;
            for (; i <= n - width; i += width)
            {
                acc += new Vector<float>(a.Slice(i, width)) * new Vector<float>(b.Slice(i, width));
            }

            sum = Vector.Sum(acc);
        }

        for (; i < n; i++)
        {
            sum += a[i] * b[i];
        }

        return sum;
    }
}
