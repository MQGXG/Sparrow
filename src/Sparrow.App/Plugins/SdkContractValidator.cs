using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Sparrow.App.Plugins;

/// <summary>
/// 插件加载前的 SDK 契约校验。
///
/// 为什么需要：清单里的 sdkVersion 只比较 major，1.x 内部的破坏性变更
/// （例如给 public record 的主构造函数加参数）不会被拦住。旧插件能正常加载，
/// 直到执行到那行代码才抛 MissingMethodException——那时已经在用户机器上了。
///
/// 这里在加载程序集前读一遍元数据，把插件引用的 SDK 成员和宿主实际提供的成员对一遍。
/// 只比对「类型 + 成员名 + 参数个数」，不解析完整参数类型：
/// 目的是抓住最常见、也最难在运行前发现的 .ctor 签名变化，而不是替代 CLR 的绑定。
/// </summary>
internal static class SdkContractValidator
{
    private const string SdkNamespace = "Sparrow.Plugin.Sdk";

    /// <summary>
    /// 返回插件引用但宿主 SDK 不存在的成员描述；空集合表示兼容。
    /// 读不了元数据时返回空集合（交给后续加载流程按原逻辑报错），
    /// 不让校验器本身成为新的失败点。
    /// </summary>
    public static IReadOnlyList<string> FindMissing(string pluginPath, Assembly sdkAssembly)
    {
        try
        {
            using var stream = File.OpenRead(pluginPath);
            using var pe = new PEReader(stream);

            if (!pe.HasMetadata)
                return [];

            var metadata = pe.GetMetadataReader();
            var references = new List<(string Type, string Member, int ParameterCount)>();

            foreach (var handle in metadata.MemberReferences)
            {
                var member = metadata.GetMemberReference(handle);

                // 只关心方法；字段签名格式不同，且很少成为兼容性破坏点
                if (member.GetKind() != MemberReferenceKind.Method)
                    continue;

                if (member.Parent.Kind != HandleKind.TypeReference)
                    continue;

                var typeReference = metadata.GetTypeReference((TypeReferenceHandle)member.Parent);
                var typeNamespace = metadata.GetString(typeReference.Namespace);

                if (!typeNamespace.Equals(SdkNamespace, StringComparison.Ordinal)
                    && !typeNamespace.StartsWith(SdkNamespace + ".", StringComparison.Ordinal))
                {
                    continue;
                }

                var typeName = typeNamespace + "." + metadata.GetString(typeReference.Name);
                var memberName = metadata.GetString(member.Name);
                var parameterCount = ReadParameterCount(metadata.GetBlobReader(member.Signature));

                references.Add((typeName, memberName, parameterCount));
            }

            return FindMissing(references, sdkAssembly);
        }
        catch (Exception)
        {
            // 坏 DLL、非托管 PE：让 PluginLoader 的常规加载路径去报错
            return [];
        }
    }

    /// <summary>纯匹配逻辑，便于单测。</summary>
    internal static IReadOnlyList<string> FindMissing(
        IReadOnlyList<(string Type, string Member, int ParameterCount)> references,
        Assembly sdkAssembly)
    {
        var missing = new List<string>();

        foreach (var (typeName, memberName, parameterCount) in references)
        {
            var type = sdkAssembly.GetType(typeName, throwOnError: false);
            if (type is null)
            {
                missing.Add($"{typeName}（类型不存在）");
                continue;
            }

            var found = memberName == ".ctor"
                ? type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    .Any(constructor => constructor.GetParameters().Length == parameterCount)
                : type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic
                        | BindingFlags.Instance | BindingFlags.Static)
                    .Any(method => method.Name == memberName
                        && method.GetParameters().Length == parameterCount);

            if (!found)
                missing.Add($"{typeName}.{memberName}（{parameterCount} 个参数）");
        }

        return missing.Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// 方法签名：CallingConvention | [GenericParamCount] | ParamCount | ...
    /// 只有 generic 标志（0x10）置位时才有 GenericParamCount。
    /// </summary>
    private static int ReadParameterCount(BlobReader reader)
    {
        var header = reader.ReadByte();

        if ((header & 0x10) != 0)
            reader.ReadCompressedInteger();

        return reader.ReadCompressedInteger();
    }
}
