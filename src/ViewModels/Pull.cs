using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public class Pull : Popup
    {
        public List<Models.Remote> Remotes => _repo.Remotes;
        public Models.Branch Current { get; }

        public bool HasSpecifiedRemoteBranch
        {
            get;
            private set;
        }

        public Models.Remote SelectedRemote
        {
            get => _selectedRemote;
            set
            {
                if (SetProperty(ref _selectedRemote, value))
                {
                    PostRemoteSelected();
                    NotifyRouteChanged();
                }
            }
        }

        public List<Models.Branch> RemoteBranches
        {
            get => _remoteBranches;
            private set => SetProperty(ref _remoteBranches, value);
        }

        [Required(ErrorMessage = "Remote branch to pull is required!!!")]
        public Models.Branch SelectedBranch
        {
            get => _selectedBranch;
            set
            {
                if (SetProperty(ref _selectedBranch, value, true))
                    NotifyRouteChanged();
            }
        }

        /// <summary>Where the commits come from, as "remote/branch".</summary>
        public string RouteSource
        {
            get
            {
                if (_selectedRemote == null)
                    return "No remote";

                return _selectedBranch == null ? _selectedRemote.Name : $"{_selectedRemote.Name}/{_selectedBranch.Name}";
            }
        }

        public string RemoteAddress => DescribeRemoteAddress(_selectedRemote?.URL);

        /// <summary>One sentence: what this pull brings in, and from where.</summary>
        public string RouteSummary
        {
            get
            {
                if (_selectedRemote == null || _selectedBranch == null)
                    return "Choose the remote branch to pull from.";

                if (!string.Equals(Current.Upstream, _selectedBranch.FullName, StringComparison.Ordinal))
                    return $"Brings {RouteSource} into {Current.Name}, which is not the branch it normally follows.";

                var behind = Current.Behind?.Count ?? 0;
                if (behind == 0)
                    return $"No new commits on {RouteSource} as of the last fetch. Pulling checks again.";

                return $"Brings {CountCommits(behind)} from {RouteSource} into {Current.Name}.";
            }
        }

        /// <summary>Shown above the choices for uncommitted work.</summary>
        public string LocalChangesSummary
        {
            get
            {
                var count = _repo.LocalChangesCount;
                return count == 1 ? "You have 1 uncommitted change. During the pull:" : $"You have {count} uncommitted changes. During the pull:";
            }
        }

        private void NotifyRouteChanged()
        {
            OnPropertyChanged(nameof(RouteSource));
            OnPropertyChanged(nameof(RemoteAddress));
            OnPropertyChanged(nameof(RouteSummary));
        }

        public bool HasLocalChanges
        {
            get => _repo.LocalChangesCount > 0;
        }

        public Models.DealWithLocalChanges DealWithLocalChanges
        {
            get;
            set;
        }

        public bool UseRebase
        {
            get => _repo.UIStates.PreferRebaseInsteadOfMerge;
            set => _repo.UIStates.PreferRebaseInsteadOfMerge = value;
        }

        public Pull(Repository repo, Models.Branch specifiedRemoteBranch)
        {
            _repo = repo;
            Current = repo.CurrentBranch;
            CanTerminate = true;

            DealWithLocalChanges = Preferences.Instance.UseStashAndReapplyByDefault ?
                Models.DealWithLocalChanges.StashAndReapply :
                Models.DealWithLocalChanges.DoNothing;

            // A rebase refuses to start over uncommitted edits, so leaving them in place would always fail.
            // Set them aside and put them back instead, so a one-click Pull works.
            if (UseRebase && HasLocalChanges && DealWithLocalChanges == Models.DealWithLocalChanges.DoNothing)
                DealWithLocalChanges = Models.DealWithLocalChanges.StashAndReapply;

            if (specifiedRemoteBranch != null)
            {
                _selectedRemote = repo.Remotes.Find(x => x.Name == specifiedRemoteBranch.Remote);
                _selectedBranch = specifiedRemoteBranch;

                var branches = new List<Models.Branch>();
                foreach (var branch in _repo.Branches)
                {
                    if (branch.Remote == specifiedRemoteBranch.Remote)
                        branches.Add(branch);
                }

                _remoteBranches = branches;
                HasSpecifiedRemoteBranch = true;
            }
            else
            {
                Models.Remote autoSelectedRemote = null;
                if (!string.IsNullOrEmpty(Current.Upstream))
                {
                    var remoteNameEndIdx = Current.Upstream.IndexOf('/', 13);
                    if (remoteNameEndIdx > 0)
                    {
                        var remoteName = Current.Upstream.Substring(13, remoteNameEndIdx - 13);
                        autoSelectedRemote = _repo.Remotes.Find(x => x.Name == remoteName);
                    }
                }

                if (autoSelectedRemote == null)
                {
                    Models.Remote remote = null;
                    if (!string.IsNullOrEmpty(_repo.Settings.DefaultRemote))
                        remote = _repo.Remotes.Find(x => x.Name == _repo.Settings.DefaultRemote);
                    _selectedRemote = remote ?? _repo.Remotes[0];
                }
                else
                {
                    _selectedRemote = autoSelectedRemote;
                }

                PostRemoteSelected();
                HasSpecifiedRemoteBranch = false;
            }
        }

        public override async Task<bool> Sure()
        {
            using var lockWatcher = _repo.LockWatcher();

            var log = _repo.CreateLog("Pull");
            Use(log);

            _cancellation = new CancellationTokenSource();
            var token = _cancellation.Token;

            var changes = await new Commands.CountLocalChanges(_repo.FullPath, false).GetResultAsync();
            Models.Stash temporary = null;
            if (changes > 0)
            {
                if (DealWithLocalChanges == Models.DealWithLocalChanges.DoNothing)
                {
                    // Do nothing, just let the pull command fail and show the error to user
                }
                else if (DealWithLocalChanges == Models.DealWithLocalChanges.StashAndReapply)
                {
                    temporary = await new Commands.Stash(_repo.FullPath).Use(log).PushTemporaryAsync("PULL_AUTO_STASH");
                    if (temporary == null)
                    {
                        log.Complete();
                        _repo.MarkWorkingCopyDirtyManually();
                        _cancellation = null;
                        return false;
                    }
                }
                else if (!await Commands.Discard.AllAsync(_repo.FullPath, true, false, false, log))
                {
                    log.Complete();
                    _repo.MarkWorkingCopyDirtyManually();
                    _cancellation = null;
                    return false;
                }
            }

            bool rs = false;
            if (!token.IsCancellationRequested)
            {
                var target = _selectedBranch;
                if (!string.IsNullOrEmpty(Current.Upstream) && target.FullName.Equals(Current.Upstream, StringComparison.Ordinal))
                    target = null;

                rs = await new Commands.Pull(
                    _repo.FullPath,
                    _selectedRemote,
                    target,
                    UseRebase).WithCancellation(token).Use(log).ExecAsync();

                if (rs)
                {
                    await _repo.AutoUpdateSubmodulesAsync(log);

                    if (temporary != null)
                        rs = await new Commands.Stash(_repo.FullPath).Use(log).PopAsync(temporary);
                }
            }

            log.Complete();

            if (_repo.SelectedViewIndex == 0)
            {
                var head = await new Commands.QueryRevisionByRefName(_repo.FullPath, "HEAD").GetResultAsync();
                _repo.NavigateToCommit(head, true);
            }

            _cancellation = null;
            return rs;
        }

        public override void Terminate()
        {
            // Just fire cancel event and UI will auto wait the `Sure` complete
            var _ = _cancellation?.CancelAsync();
        }

        private void PostRemoteSelected()
        {
            var remoteName = _selectedRemote.Name;
            var branches = new List<Models.Branch>();
            foreach (var branch in _repo.Branches)
            {
                if (!branch.IsLocal && branch.Remote.Equals(remoteName, StringComparison.Ordinal))
                    branches.Add(branch);
            }

            Models.Branch selected = null;
            if (!string.IsNullOrEmpty(Current.Upstream))
                selected = branches.Find(x => x.FullName.Equals(Current.Upstream, StringComparison.Ordinal));

            if (selected == null)
                selected = branches.Find(x => x.Name.Equals(Current.Name, StringComparison.Ordinal));

            RemoteBranches = branches;
            SelectedBranch = selected;
        }

        private readonly Repository _repo = null;
        private Models.Remote _selectedRemote = null;
        private List<Models.Branch> _remoteBranches = null;
        private Models.Branch _selectedBranch = null;
        private CancellationTokenSource _cancellation = null;
    }
}
