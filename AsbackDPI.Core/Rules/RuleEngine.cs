using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using AsbackDPI.Core.Models;

namespace AsbackDPI.Core.Rules
{
    public class RuleEngine
    {
        private readonly AppConfig _config;
        private readonly List<Regex> _directRegexes = new();
        private readonly List<Regex> _targetRegexes = new();
        private readonly object _lock = new();

        public RuleEngine(AppConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            RebuildRules();
        }

        public void RebuildRules()
        {
            lock (_lock)
            {
                _directRegexes.Clear();
                foreach (var domain in _config.DirectDomains)
                {
                    _directRegexes.Add(WildcardToRegex(domain));
                }

                _targetRegexes.Clear();
                foreach (var domain in _config.TargetDomains)
                {
                    _targetRegexes.Add(WildcardToRegex(domain));
                }
            }
        }

        public bool IsDirect(string host)
        {
            if (string.IsNullOrWhiteSpace(host)) return false;
            var cleanHost = CleanHost(host);

            lock (_lock)
            {
                foreach (var regex in _directRegexes)
                {
                    if (regex.IsMatch(cleanHost)) return true;
                }
            }
            return false;
        }

        public bool IsTarget(string host)
        {
            if (string.IsNullOrWhiteSpace(host)) return false;
            var cleanHost = CleanHost(host);

            lock (_lock)
            {
                foreach (var regex in _targetRegexes)
                {
                    if (regex.IsMatch(cleanHost)) return true;
                }
            }
            return false;
        }

        public bool ShouldApplyDpi(string host, RoutingMode mode)
        {
            if (string.IsNullOrWhiteSpace(host)) return false;
            var cleanHost = CleanHost(host);

            // Bankalar ve Xbox gibi doğrudan erişim listesindeki sitelere ASLA DPI uygulanmaz!
            if (IsDirect(cleanHost))
            {
                return false;
            }

            if (mode == RoutingMode.SmartBlacklist)
            {
                // Sadece hedef listede varsa DPI uygula
                return IsTarget(cleanHost);
            }
            else // GlobalProtected
            {
                // Doğrudan listede olmayan her şeye uygula
                return true;
            }
        }

        private static string CleanHost(string host)
        {
            var clean = host.Trim();
            var colonIndex = clean.IndexOf(':');
            if (colonIndex > 0)
            {
                clean = clean.Substring(0, colonIndex);
            }
            return clean.ToLowerInvariant();
        }

        private static Regex WildcardToRegex(string pattern)
        {
            pattern = pattern.Trim().ToLowerInvariant();
            if (pattern.StartsWith("*."))
            {
                var baseDomain = Regex.Escape(pattern.Substring(2));
                return new Regex($@"^(.*\.)?{baseDomain}$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
            }
            else if (pattern.StartsWith("*"))
            {
                var baseDomain = Regex.Escape(pattern.Substring(1));
                return new Regex($@".*{baseDomain}$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
            }
            else
            {
                return new Regex($@"^{Regex.Escape(pattern)}$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
            }
        }
    }
}

