using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace ProjectHollywood.Networking
{
    internal static class NetCloudReflection
    {
        public static Type FindType(params string[] typeNames)
        {
            for (int i = 0; i < typeNames.Length; i++)
            {
                string typeName = typeNames[i];
                if (string.IsNullOrWhiteSpace(typeName))
                {
                    continue;
                }

                Type direct = Type.GetType(typeName, false);
                if (direct != null)
                {
                    return direct;
                }
            }

            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < typeNames.Length; i++)
            {
                string normalized = StripAssemblyName(typeNames[i]);
                if (string.IsNullOrWhiteSpace(normalized))
                {
                    continue;
                }

                for (int j = 0; j < assemblies.Length; j++)
                {
                    Type found = assemblies[j].GetType(normalized, false);
                    if (found != null)
                    {
                        return found;
                    }
                }
            }

            return null;
        }

        public static bool HasType(params string[] typeNames)
        {
            return FindType(typeNames) != null;
        }

        public static bool TrySetMember(object target, string memberName, object value)
        {
            if (target == null || string.IsNullOrWhiteSpace(memberName))
            {
                return false;
            }

            Type type = target as Type ?? target.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var property = type.GetProperty(memberName, flags);
            if (property != null && property.CanWrite)
            {
                try
                {
                    property.SetValue(target is Type ? null : target, Coerce(value, property.PropertyType), null);
                    return true;
                }
                catch (Exception)
                {
                    return false;
                }
            }

            var field = type.GetField(memberName, flags);
            if (field != null)
            {
                try
                {
                    field.SetValue(target is Type ? null : target, Coerce(value, field.FieldType));
                    return true;
                }
                catch (Exception)
                {
                    return false;
                }
            }

            return false;
        }

        public static object GetMember(object target, string memberName)
        {
            if (target == null || string.IsNullOrWhiteSpace(memberName))
            {
                return null;
            }

            Type type = target as Type ?? target.GetType();
            object instance = target is Type ? null : target;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var property = type.GetProperty(memberName, flags);
            if (property != null && property.CanRead)
            {
                try
                {
                    return property.GetValue(instance, null);
                }
                catch (Exception)
                {
                    return null;
                }
            }

            var field = type.GetField(memberName, flags);
            if (field == null)
            {
                return null;
            }

            try
            {
                return field.GetValue(instance);
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static object GetMemberSafe(object target, string memberName)
        {
            try
            {
                return GetMember(target, memberName);
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static string GetStringMember(object target, string memberName)
        {
            object value = GetMember(target, memberName);
            return value != null ? value.ToString() : null;
        }

        public static int GetIntMember(object target, string memberName, int fallback = 0)
        {
            object value = GetMember(target, memberName);
            if (value == null)
            {
                return fallback;
            }

            return int.TryParse(value.ToString(), out int parsed) ? parsed : fallback;
        }

        public static bool GetBoolMember(object target, string memberName)
        {
            object value = GetMember(target, memberName);
            return value is bool boolValue && boolValue;
        }

        public static object GetSingletonInstance(Type type)
        {
            return GetMember(type, "Instance");
        }

        public static async Task<object> AwaitTaskObject(object taskObject, int timeoutMilliseconds = 0)
        {
            if (!(taskObject is Task task))
            {
                throw new InvalidOperationException("Online service method did not return a Task.");
            }

            if (timeoutMilliseconds > 0 && !task.IsCompleted)
            {
                using (var timeout = new CancellationTokenSource())
                {
                    try
                    {
                        if (await Task.WhenAny(task, Task.Delay(timeoutMilliseconds, timeout.Token)) != task)
                        {
                            // The SDK still owns its task. Observe a later fault after we stop waiting.
                            _ = task.ContinueWith(completed => { _ = completed.Exception; },
                                CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted
                                | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                            throw new TimeoutException(
                                "Online service request timed out after " + timeoutMilliseconds + "ms.");
                        }
                    }
                    finally { timeout.Cancel(); }
                }
            }

            await task;
            var result = task.GetType().GetProperty("Result", BindingFlags.Instance | BindingFlags.Public);
            // Some runtimes implement async Task using Task<VoidTaskResult>; that is not SDK data.
            return result != null && result.PropertyType.FullName != "System.Threading.Tasks.VoidTaskResult"
                ? result.GetValue(task, null) : null;
        }

        public static object Invoke(object target, string methodName, params object[] args)
        {
            if (target == null || string.IsNullOrWhiteSpace(methodName))
            {
                return null;
            }

            Type type = target as Type ?? target.GetType();
            object instance = target is Type ? null : target;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo[] methods = type.GetMethods(flags);
            MethodInfo best = null;
            object[] bestArguments = null;
            bool ambiguous = false;
            int bestScore = -1;
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo method = methods[i];
                if (!string.Equals(method.Name, methodName, StringComparison.Ordinal)
                    || method.ContainsGenericParameters || (instance == null && !method.IsStatic))
                {
                    continue;
                }

                ParameterInfo[] parameters = method.GetParameters();
                if (!CanUseParameters(parameters, args))
                {
                    continue;
                }

                object[] candidateArguments;
                try
                {
                    candidateArguments = BuildArguments(parameters, args);
                }
                catch (Exception ex) when (ex is ArgumentException || ex is FormatException
                    || ex is InvalidCastException || ex is OverflowException)
                {
                    // Validate conversions before selecting or invoking an optional SDK overload.
                    continue;
                }

                int score = MatchScore(parameters, args);
                if (score > bestScore)
                {
                    best = method;
                    bestScore = score;
                    bestArguments = candidateArguments;
                    ambiguous = false;
                }
                else if (score == bestScore)
                {
                    ambiguous = true;
                }
            }

            if (best == null || ambiguous)
            {
                return null;
            }

            try
            {
                return best.Invoke(instance, bestArguments);
            }
            catch (TargetInvocationException)
            {
                // Optional SDK methods are allowed to disappear or throw when a package is only
                // partially installed. Treat that as an unavailable capability so callers can
                // surface a normal cloud-service result instead of crashing the session loop.
                return null;
            }
            catch (ArgumentException)
            {
                return null;
            }

        }

        private static int MatchScore(ParameterInfo[] parameters, object[] args)
        {
            if (args == null)
            {
                args = Array.Empty<object>();
            }

            int score = parameters.Length == args.Length ? 4 : 0;
            for (int i = 0; i < args.Length && i < parameters.Length; i++)
            {
                object arg = args[i];
                if (arg != null && parameters[i].ParameterType == arg.GetType())
                {
                    score += 2;
                }
                else if (arg != null && parameters[i].ParameterType.IsInstanceOfType(arg))
                {
                    score++;
                }
            }

            return score;
        }

        public static Task<object> CallPlayFabAsync(string methodName, string requestTypeName, Action<object> configureRequest)
        {
            Type apiType = FindType("PlayFab.PlayFabClientAPI, PlayFabSDK", "PlayFab.PlayFabClientAPI");
            Type requestType = FindType(requestTypeName + ", PlayFabSDK", requestTypeName);
            if (apiType == null || requestType == null)
            {
                return Task.FromException<object>(
                    new InvalidOperationException("PlayFab Unity SDK is not installed."));
            }

            object request = Activator.CreateInstance(requestType);
            configureRequest?.Invoke(request);

            MethodInfo method = apiType.GetMethods(BindingFlags.Static | BindingFlags.Public)
                .FirstOrDefault(candidate =>
                {
                    if (!string.Equals(candidate.Name, methodName, StringComparison.Ordinal))
                    {
                        return false;
                    }

                    ParameterInfo[] parameters = candidate.GetParameters();
                    return parameters.Length >= 3 && parameters[0].ParameterType.IsAssignableFrom(requestType);
                });

            if (method == null)
            {
                return Task.FromException<object>(
                    new MissingMethodException(apiType.FullName, methodName));
            }

            var methodParameters = method.GetParameters();
            var tcs = new TaskCompletionSource<object>();
            Delegate success = CreateAction(methodParameters[1].ParameterType.GetGenericArguments()[0],
                value => tcs.TrySetResult(value));
            Delegate failure = CreateAction(methodParameters[2].ParameterType.GetGenericArguments()[0],
                value => tcs.TrySetException(new InvalidOperationException(DescribePlayFabError(value))));

            object[] callArgs = new object[methodParameters.Length];
            callArgs[0] = request;
            callArgs[1] = success;
            callArgs[2] = failure;
            method.Invoke(null, callArgs);
            return tcs.Task;
        }

        public static Delegate CreateAction(Type parameterType, Action<object> handler)
        {
            var thunk = new ActionThunk(handler);
            MethodInfo method = typeof(ActionThunk)
                .GetMethod(nameof(ActionThunk.Handle), BindingFlags.Instance | BindingFlags.Public)
                .MakeGenericMethod(parameterType);
            return Delegate.CreateDelegate(typeof(Action<>).MakeGenericType(parameterType), thunk, method);
        }

        public static object CreateStringDictionary(Type valueType)
        {
            Type dictionaryType = typeof(Dictionary<,>).MakeGenericType(typeof(string), valueType);
            return Activator.CreateInstance(dictionaryType);
        }

        public static void DictionarySet(object dictionary, string key, object value)
        {
            if (dictionary == null)
            {
                return;
            }

            dictionary.GetType().GetProperty("Item").SetValue(dictionary, value, new object[] { key });
        }

        public static IEnumerable<object> Enumerate(object collection)
        {
            if (collection is IEnumerable enumerable)
            {
                foreach (object item in enumerable)
                {
                    yield return item;
                }
            }
        }

        private static bool CanUseParameters(ParameterInfo[] parameters, object[] args)
        {
            if (args == null)
            {
                args = Array.Empty<object>();
            }

            if (args.Length > parameters.Length)
            {
                return false;
            }

            for (int i = 0; i < args.Length; i++)
            {
                object arg = args[i];
                Type parameterType = parameters[i].ParameterType;
                if (arg == null)
                {
                    if (parameterType.IsValueType && Nullable.GetUnderlyingType(parameterType) == null)
                    {
                        return false;
                    }

                    continue;
                }

                if (!parameterType.IsInstanceOfType(arg) && !CanCoerce(arg, parameterType))
                {
                    return false;
                }
            }

            for (int i = args.Length; i < parameters.Length; i++)
            {
                if (!parameters[i].IsOptional)
                {
                    return false;
                }
            }

            return true;
        }

        private static object[] BuildArguments(ParameterInfo[] parameters, object[] args)
        {
            if (args == null)
            {
                args = Array.Empty<object>();
            }

            object[] finalArgs = new object[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                if (i < args.Length)
                {
                    finalArgs[i] = Coerce(args[i], parameters[i].ParameterType);
                }
                else
                {
                    finalArgs[i] = parameters[i].DefaultValue;
                }
            }

            return finalArgs;
        }

        private static bool CanCoerce(object value, Type targetType)
        {
            if (value == null)
            {
                return true;
            }

            Type sourceType = value.GetType();
            if (targetType.IsAssignableFrom(sourceType))
            {
                return true;
            }

            Type nonNullable = Nullable.GetUnderlyingType(targetType) ?? targetType;
            return nonNullable.IsEnum
                || nonNullable == typeof(string)
                || nonNullable == typeof(int)
                || nonNullable == typeof(float)
                || nonNullable == typeof(double)
                || nonNullable == typeof(bool)
                || nonNullable == typeof(ushort);
        }

        private static object Coerce(object value, Type targetType)
        {
            if (value == null)
            {
                return null;
            }

            Type nonNullable = Nullable.GetUnderlyingType(targetType) ?? targetType;
            if (nonNullable.IsInstanceOfType(value))
            {
                return value;
            }

            if (nonNullable.IsEnum)
            {
                return value is string text
                    ? Enum.Parse(nonNullable, text)
                    : Enum.ToObject(nonNullable, value);
            }

            if (nonNullable == typeof(string))
            {
                return value.ToString();
            }

            return Convert.ChangeType(value, nonNullable);
        }

        private static string StripAssemblyName(string typeName)
        {
            if (string.IsNullOrWhiteSpace(typeName))
            {
                return null;
            }

            int comma = typeName.IndexOf(',');
            return comma >= 0 ? typeName.Substring(0, comma).Trim() : typeName.Trim();
        }

        private static string DescribePlayFabError(object error)
        {
            if (error == null)
            {
                return "PlayFab request failed.";
            }

            object reportValue = Invoke(error, "GenerateErrorReport");
            string report = reportValue != null ? reportValue.ToString() : null;
            if (!string.IsNullOrWhiteSpace(report))
            {
                return report;
            }

            string message = GetStringMember(error, "ErrorMessage");
            if (!string.IsNullOrWhiteSpace(message))
            {
                return message;
            }

            return error.ToString();
        }

        private sealed class ActionThunk
        {
            private readonly Action<object> handler;

            public ActionThunk(Action<object> handler)
            {
                this.handler = handler;
            }

            public void Handle<T>(T value)
            {
                handler?.Invoke(value);
            }
        }
    }
}
