using System;
using System.Collections.Generic;

namespace RDP_Portal
{
    /// <summary>
    /// .rdp 文本的合并逻辑。刻意不依赖 WinForms 与文件 IO，便于单元测试。
    /// </summary>
    public static class RdpFile
    {
        /// <summary>
        /// 保留 existing 中所有不以 removePrefixes 开头的行，再按顺序追加 generated。
        /// 这样 mstsc 自行维护的未知键（网关、认证等）不会被本程序覆盖。
        /// </summary>
        public static List<string> Merge(
            IEnumerable<string> existing,
            IEnumerable<string> generated,
            IEnumerable<string> removePrefixes)
        {
            var prefixes = new List<string>(removePrefixes);
            var result = new List<string>();

            foreach (var line in existing)
            {
                var keep = true;

                foreach (var prefix in prefixes)
                {
                    if (line.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        keep = false;
                        break;
                    }
                }

                if (keep)
                {
                    result.Add(line);
                }
            }

            result.AddRange(generated);
            return result;
        }
    }
}
