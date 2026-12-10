using Microsoft.CodeAnalysis;
using System.Text;
using WebSockets.Otp.Core.Utils;

namespace WebSockets.Otp.Core.Tests;

public class GeneratedTrie
{
    private readonly Func<ReadOnlyMemory<byte>, int> _resolve;

    public GeneratedTrie(byte[][] values)
    {
        var code = CSharpTrieCodeGenerator.GenerateTrie(values);

        var references = new[]
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location)
        };

        var assembly = CSharpCompiler.Compile(code, references);
        var type = assembly.GetType("GeneratedTrie") ?? throw new NullReferenceException();
        var method = type.GetMethod("Resolve") ?? throw new NullReferenceException();

        _resolve = method.CreateDelegate<Func<ReadOnlyMemory<byte>, int>>();
    }

    public int Resolve(System.ReadOnlyMemory<byte> b) => _resolve(b);
}

public class GeneratedTrieTests
{
    private static byte[] ToBytes(string s) => Encoding.UTF8.GetBytes(s);

    private static IEnumerable<byte[]> AllBinaryArrays(int len)
    {
        if (len == 0)
        {
            yield return Array.Empty<byte>();
            yield break;
        }

        foreach (var prefix in AllBinaryArrays(len - 1))
        {
            var withZero = new byte[len];
            Array.Copy(prefix, withZero, len - 1);
            withZero[len - 1] = 0;
            yield return withZero;

            var withOne = new byte[len];
            Array.Copy(prefix, withOne, len - 1);
            withOne[len - 1] = 1;
            yield return withOne;
        }
    }

    [Fact]
    public void Resolve_AllBinaryPermutationsUpToLength_ResolvesEveryPermutationAccurately()
    {
        const int maxLen = 7; // 2^0 + 2^1 + ... + 2^7 = 255 total sequences

        var entries = new List<byte[]>();

        for (int len = 1; len <= maxLen; len++)
        {
            foreach (var seq in AllBinaryArrays(len))
            {
                entries.Add(seq);
            }
        }

        var trie = new GeneratedTrie([.. entries]);

        for (int i = 0; i < entries.Count; i++)
        {
            Assert.Equal(i, trie.Resolve(entries[i]));
        }

        foreach (var longerSeq in AllBinaryArrays(maxLen + 1))
        {
            Assert.Equal(-1, trie.Resolve(longerSeq));
        }
    }

    [Fact]
    public void Resolve_SparseBinaryPermutations_DistinguishesPresentFromAbsent()
    {
        const int targetLen = 5;
        var allTargetLen = AllBinaryArrays(targetLen).ToList();

        var inserted = new List<byte[]>();
        var absent = new List<byte[]>();

        for (int i = 0; i < allTargetLen.Count; i++)
        {
            var seq = allTargetLen[i];
            if (seq.Count(b => b == 1) % 2 == 0)
            {
                inserted.Add(seq);
            }
            else
            {
                absent.Add(seq);
            }
        }

        var trie = new GeneratedTrie([.. inserted]);

        for (int i = 0; i < inserted.Count; i++)
        {
            Assert.Equal(i, trie.Resolve(inserted[i]));
        }

        foreach (var missingSeq in absent)
        {
            Assert.Equal(-1, trie.Resolve(missingSeq));
        }

        for (int len = 0; len < targetLen; len++)
        {
            foreach (var prefix in AllBinaryArrays(len))
            {
                Assert.Equal(-1, trie.Resolve(prefix));
            }
        }

        foreach (var longer in AllBinaryArrays(targetLen + 1))
        {
            Assert.Equal(-1, trie.Resolve(longer));
        }
    }

    [Fact]
    public void Resolve_ExactMatch_ReturnsExpectedIndex()
    {
        var trie = new GeneratedTrie(new[]
        {
            ToBytes("apple"),
            ToBytes("banana"),
            ToBytes("cherry")
        });

        Assert.Equal(0, trie.Resolve(ToBytes("apple")));
        Assert.Equal(1, trie.Resolve(ToBytes("banana")));
        Assert.Equal(2, trie.Resolve(ToBytes("cherry")));
    }

    [Fact]
    public void Resolve_SharedPrefixes_DistinguishesKeysProperly()
    {
        var trie = new GeneratedTrie(new[]
        {
            ToBytes("a"),
            ToBytes("ap"),
            ToBytes("app"),
            ToBytes("apple"),
            ToBytes("applesauce")
        });

        Assert.Equal(0, trie.Resolve(ToBytes("a")));
        Assert.Equal(1, trie.Resolve(ToBytes("ap")));
        Assert.Equal(2, trie.Resolve(ToBytes("app")));
        Assert.Equal(3, trie.Resolve(ToBytes("apple")));
        Assert.Equal(4, trie.Resolve(ToBytes("applesauce")));
    }

    [Fact]
    public void Resolve_PrefixOfExistingKeyNotInTrie_ReturnsMinusOne()
    {
        var trie = new GeneratedTrie(new[]
        {
            (ToBytes("apple"))
        });

        // "app" is a prefix of "apple", but wasn't explicitly added
        Assert.Equal(-1, trie.Resolve(ToBytes("app")));
        Assert.Equal(-1, trie.Resolve(ToBytes("a")));
    }

    [Fact]
    public void Resolve_SuperstringOfExistingKey_ReturnsMinusOne()
    {
        var trie = new GeneratedTrie(new[]
        {
            (ToBytes("app"))
        });

        // "apple" starts with "app", should not match
        Assert.Equal(-1, trie.Resolve(ToBytes("apple")));
    }

    [Fact]
    public void Resolve_NonExistentKey_ReturnsMinusOne()
    {
        var trie = new GeneratedTrie(new[]
        {
            (ToBytes("cat")),
            (ToBytes("dog"))
        });

        Assert.Equal(-1, trie.Resolve(ToBytes("bird")));
        Assert.Equal(-1, trie.Resolve(ToBytes("caX")));
    }

    [Fact]
    public void Resolve_EmptyTrie_ReturnsMinusOne()
    {
        var trie = new GeneratedTrie(new byte[0][]);

        Assert.Equal(-1, trie.Resolve(ToBytes("anything")));
        Assert.Equal(-1, trie.Resolve(ReadOnlyMemory<byte>.Empty));
    }

    [Fact]
    public void Resolve_EmptyByteSequence_MatchesOnlyIfEmptyKeyRegistered()
    {
        var trieWithoutEmpty = new GeneratedTrie(new[]
        {
            (ToBytes("a"))
        });

        var trieWithEmpty = new GeneratedTrie(new[]
        {
            ([]),
            (ToBytes("a"))
        });

        Assert.Equal(-1, trieWithoutEmpty.Resolve(ReadOnlyMemory<byte>.Empty));
        Assert.Equal(-1, trieWithoutEmpty.Resolve(Array.Empty<byte>()));

        Assert.Equal(0, trieWithEmpty.Resolve(ReadOnlyMemory<byte>.Empty));
        Assert.Equal(0, trieWithEmpty.Resolve(Array.Empty<byte>()));
    }

    [Fact]
    public void Resolve_SlicedReadOnlyMemory_MatchesUnderlyingSliceOnly()
    {
        var trie = new GeneratedTrie(
        [
            (ToBytes("target"))
        ]);

        byte[] buffer = ToBytes("prefix_target_suffix");
        ReadOnlyMemory<byte> slice = buffer.AsMemory(7, 6); // "target"

        Assert.Equal(0, trie.Resolve(slice));
        Assert.Equal(-1, trie.Resolve(buffer.AsMemory(7, 7))); // "target_"
        Assert.Equal(-1, trie.Resolve(buffer.AsMemory(6, 6))); // "_targe"
    }

    [Fact]
    public void Resolve_ZeroIndex_ReturnsZeroAndNotMinusOne()
    {
        var trie = new GeneratedTrie(new[]
        {
            (ToBytes("first"))
        });

        Assert.Equal(0, trie.Resolve(ToBytes("first")));
    }

    [Fact]
    public void Resolve_ArbitraryBinaryAndBoundaryBytes_MatchesAccurately()
    {
        // Tests 0x00 (null terminator) and 0xFF (max byte) edge cases
        byte[] binary1 = new byte[] { 0x00, 0x01, 0xFF };
        byte[] binary2 = new byte[] { 0x00, 0x01, 0xFF, 0x00 };
        byte[] utf8MultiByte = Encoding.UTF8.GetBytes("Привет🚀");

        var trie = new GeneratedTrie(
        [
            (binary1),
            (binary2),
            (utf8MultiByte)
        ]);

        Assert.Equal(0, trie.Resolve(binary1));
        Assert.Equal(1, trie.Resolve(binary2));
        Assert.Equal(2, trie.Resolve(utf8MultiByte));
        Assert.Equal(-1, trie.Resolve(new byte[] { 0x00, 0x01 }));
    }

    [Fact]
    public void Resolve_CaseSensitivity_TreatsDifferentCasesAsDistinct()
    {
        var trie = new GeneratedTrie(new[]
        {
            (ToBytes("Token")),
            (ToBytes("token"))
        });

        Assert.Equal(0, trie.Resolve(ToBytes("Token")));
        Assert.Equal(1, trie.Resolve(ToBytes("token")));
        Assert.Equal(-1, trie.Resolve(ToBytes("TOKEN")));
    }

    [Fact]
    public void Resolve_LargeDataset_FindsAllEntriesAccurately()
    {
        const int count = 1000;
        var entries = new byte[count][];

        for (int i = 0; i < count; i++)
        {
            entries[i] = (ToBytes($"key_{i}_payload"));
        }

        var trie = new GeneratedTrie(entries);

        for (int i = 0; i < count; i++)
        {
            Assert.Equal(i, trie.Resolve(ToBytes($"key_{i}_payload")));
        }

        Assert.Equal(-1, trie.Resolve(ToBytes($"key_{count}_payload")));
    }

    private static readonly string[] _controllersPaths = new[]
{
        "/api/users",
        "/api/users/{id}",
        "/api/users/{id}/profile",
        "/api/users/{id}/avatar",
        "/api/users/{id}/settings",
        "/api/users/{id}/roles",
        "/api/users/{id}/permissions",
        "/api/users/{id}/sessions",
        "/api/users/{id}/activity",
        "/api/users/me",
        "/api/users/search",
        "/api/users/export",
        "/api/users/import",
        "/api/users/bulk",
        "/api/users/activate",
        "/api/users/deactivate",

        "/api/auth/login",
        "/api/auth/logout",
        "/api/auth/register",
        "/api/auth/refresh",
        "/api/auth/forgot-password",
        "/api/auth/reset-password",
        "/api/auth/verify-email",
        "/api/auth/confirm-email",
        "/api/auth/change-password",
        "/api/auth/two-factor/enable",
        "/api/auth/two-factor/disable",
        "/api/auth/two-factor/verify",
        "/api/auth/sso/callback",
        "/api/auth/oauth/google",
        "/api/auth/oauth/github",
        "/api/auth/oauth/microsoft",

        "/api/products",
        "/api/products/{id}",
        "/api/products/{id}/images",
        "/api/products/{id}/reviews",
        "/api/products/{id}/variants",
        "/api/products/{id}/inventory",
        "/api/products/{id}/related",
        "/api/products/{id}/recommendations",
        "/api/products/search",
        "/api/products/filter",
        "/api/products/categories",
        "/api/products/brands",
        "/api/products/featured",
        "/api/products/new-arrivals",
        "/api/products/on-sale",
        "/api/products/bulk-update",

        "/api/orders",
        "/api/orders/{id}",
        "/api/orders/{id}/items",
        "/api/orders/{id}/status",
        "/api/orders/{id}/history",
        "/api/orders/{id}/invoice",
        "/api/orders/{id}/shipping",
        "/api/orders/{id}/tracking",
        "/api/orders/{id}/cancel",
        "/api/orders/{id}/refund",
        "/api/orders/{id}/return",
        "/api/orders/my-orders",
        "/api/orders/pending",
        "/api/orders/completed",
        "/api/orders/export",

        "/api/customers",
        "/api/customers/{id}",
        "/api/customers/{id}/orders",
        "/api/customers/{id}/addresses",
        "/api/customers/{id}/payment-methods",
        "/api/customers/{id}/wishlist",
        "/api/customers/{id}/cart",
        "/api/customers/{id}/loyalty",
        "/api/customers/search",
        "/api/customers/segments",
        "/api/customers/analytics",
        "chats/get",
        "chats/getOrCreate",
    };

    [Fact]
    public void Resolve_Pre_Defined_Conterollers_Paths()
    {
        byte[][] bytes = [.. _controllersPaths.Select(ToBytes)];
        var trie = new GeneratedTrie(bytes);

        for (int i = 0; i < bytes.Length; i++)
        {
            Assert.Equal(i, trie.Resolve(bytes[i]));
        }
    }
}
